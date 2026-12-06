import logging
import math
import os
import tempfile
import wave

from flask import Flask, jsonify, request
from services.tts_engine import generate_audio
from services.feedback_service import (
    evaluate_mcq_answers,
    evaluate_speaking_answer,
    evaluate_speaking_summary,
)
from services.llm_client import LLMConfigurationError, LLMProviderError
from services.report_service import (
    save_mcq_feedback,
    save_mcq_result,
    save_speaking_session,
)
from services.speech_recognition import transcribe_audio
from db_config import DB_CONFIG
import mysql.connector
import random
import pyttsx3
from datetime import datetime

app = Flask(__name__)
app.config["MAX_CONTENT_LENGTH"] = 50 * 1024 * 1024

MCQ_QUESTION_LIMIT = 5
SPEAKING_QUESTION_LIMIT = 3

# ================= DB =================
def get_connection():
    return mysql.connector.connect(**DB_CONFIG)

# ================= HOME =================
@app.route('/')
def home():
    return jsonify({"message": "Backend Running!"})

# ================= MCQ =================
@app.route('/get_mcq/<domain>', methods=['GET'])
def get_mcq(domain):
    try:
        conn = get_connection()
        cursor = conn.cursor(dictionary=True)

        query = "SELECT * FROM question WHERE option_a IS NOT NULL"
        cursor.execute(query)
        questions = cursor.fetchall()

        if not questions:
            return jsonify([{
                "question": "Fallback question?",
                "options": [
                    {"text": "Option A", "score": 4},
                    {"text": "Option B", "score": 2},
                    {"text": "Option C", "score": 0},
                    {"text": "Option D", "score": 0}
                ]
            }])

        random.shuffle(questions)
        questions = questions[:MCQ_QUESTION_LIMIT]

        final = []
        for q in questions:
            options = [
                {"text": q['option_a'], "score": 4},
                {"text": q['option_b'], "score": 2},
                {"text": q['option_c'], "score": 0},
                {"text": q['option_d'], "score": 0},
            ]
            random.shuffle(options)

            final.append({
                "question": q['question_text'],
                "options": options
            })

        return jsonify(final)

    except Exception as e:
        print("MCQ ERROR:", e)
        return jsonify({"error": str(e)}), 500

    finally:
        cursor.close()
        conn.close()

# ================= SPEAKING =================
@app.route('/get_speaking', methods=['GET'])
def get_speaking():
    try:
        domain_ids_str = request.args.get('domain_ids', None)
        difficulty = request.args.get('difficulty', None)

        conn = get_connection()
        cursor = conn.cursor(dictionary=True)

        query = """
            SELECT q.question_text, q.domain_id, q.difficulty_level, d.domain_name
            FROM question q
            LEFT JOIN domain d ON d.domain_id = q.domain_id
            WHERE q.option_a IS NULL
        """
        params = []

        if domain_ids_str:
            domain_ids = [int(d) for d in domain_ids_str.split(',')]
            placeholders = ','.join(['%s'] * len(domain_ids))
            query += f" AND q.domain_id IN ({placeholders})"
            params.extend(domain_ids)

        if difficulty:
            query += " AND q.difficulty_level = %s"
            params.append(int(difficulty))

        cursor.execute(query, params)
        questions = cursor.fetchall()

        random.shuffle(questions)
        selected = questions[:SPEAKING_QUESTION_LIMIT]

        final = [
            {
                "question": q["question_text"],
                "domain_id": q["domain_id"],
                "domain": q["domain_name"] or "",
                "difficulty_level": q["difficulty_level"],
                "options": [],
            }
            for q in selected
        ]
        return jsonify(final)

    except Exception as e:
        print("SPEAKING ERROR:", e)
        return jsonify({"error": str(e)}), 500

    finally:
        cursor.close()
        conn.close()

@app.route('/speak', methods=['POST'])
def speak():
    try:
        #text = request.form.get("text")
        text = request.form.get("text")
        if not text or text.strip() == "":
            print("ERROR: Empty text received")
            return jsonify({"error": "Empty text"}), 400
        avatar_id = int(request.form.get("avatar_id", 0))

        filename = generate_audio(text, avatar_id)

        return jsonify({
            "status": "success",
            "audio": filename
        })

    except Exception as e:
        print("TTS ERROR:", e)
        return jsonify({"error": str(e)}), 500


# ================= SESSION SAVE =================
@app.route('/save_session', methods=['POST'])
def save_session():
    data = request.get_json(silent=True)
    if not isinstance(data, dict):
        return jsonify({"error": "A JSON session report is required"}), 400
    if not isinstance(data.get("answers", []), list):
        return jsonify({"error": "answers must be a JSON array"}), 400
    if not isinstance(data.get("times", []), list):
        return jsonify({"error": "times must be a JSON array"}), 400
    duration = data.get("duration", 0)
    if not isinstance(duration, int) or isinstance(duration, bool) or duration < 0:
        return jsonify({"error": "duration must be a non-negative integer"}), 400
    times = data.get("times", [])
    if any(
        not isinstance(value, (int, float))
        or isinstance(value, bool)
        or not math.isfinite(value)
        or value < 0
        for value in times
    ):
        return jsonify({"error": "times must contain non-negative numbers"}), 400
    answers = data.get("answers", [])
    if answers and len(answers) != len(times):
        return jsonify({"error": "Each processed answer must have a matching duration"}), 400
    for answer in answers:
        if not isinstance(answer, dict) or any(
            not isinstance(answer.get(field), str) or not answer[field].strip()
            for field in ("question", "audio_filename", "transcript")
        ):
            return jsonify({
                "error": (
                    "Each speaking answer requires question, audio_filename, and transcript"
                )
            }), 400
        if (
            not isinstance(answer.get("duration"), int)
            or isinstance(answer["duration"], bool)
            or answer["duration"] < 0
        ):
            return jsonify({"error": "Each speaking answer requires a non-negative duration"}), 400
        if not isinstance(answer.get("feedback"), dict):
            return jsonify({"error": "Each speaking answer requires structured feedback"}), 400

    try:
        session_id = save_speaking_session(data)
        return jsonify({"status": "saved", "session_id": session_id})
    except Exception as error:
        logging.exception("Could not save speaking interview session")
        if isinstance(error, mysql.connector.Error) and error.errno in (1054, 1146):
            return jsonify({
                "error": (
                    "The database report schema is missing required columns or tables. "
                    "Apply backend/migrations/001_ai_interview_reports.sql to database "
                    "'{}' and retry.".format(DB_CONFIG["database"])
                )
            }), 503
        return jsonify({"error": "Could not persist the speaking interview report"}), 500

# ================= SCORE =================

@app.route('/submit_score', methods=['POST'])
def submit_score():
    data = request.get_json(silent=True)
    if not isinstance(data, dict) or not isinstance(data.get("answers"), list):
        return jsonify({"error": "answers must be provided as a JSON array"}), 400

    answers = data["answers"]
    if not answers:
        return jsonify({"error": "At least one MCQ answer is required"}), 400
    for answer in answers:
        if not isinstance(answer, dict) or any(
            not isinstance(answer.get(field), str) or not answer[field].strip()
            for field in ("question", "selected_answer", "correct_answer")
        ):
            return jsonify({
                "error": (
                    "Each answer requires question, selected_answer, "
                    "and correct_answer strings"
                )
            }), 400
        if (
            not isinstance(answer.get("score"), int)
            or isinstance(answer["score"], bool)
            or not 0 <= answer["score"] <= 4
        ):
            return jsonify({"error": "Each answer score must be an integer from 0 to 4"}), 400

    total = sum(answer["score"] for answer in answers)
    percentage = round((total / (len(answers) * 4)) * 100, 2)

    try:
        session_id = save_mcq_result(
            data.get("username", "Unknown"),
            total,
            percentage,
            answers,
        )
    except Exception:
        logging.exception("Could not persist MCQ answers")
        return jsonify({"error": "Could not persist MCQ answers"}), 500

    try:
        feedback = evaluate_mcq_answers(answers)
        save_mcq_feedback(session_id, feedback)
    except LLMConfigurationError as error:
        return jsonify({
            "status": "error",
            "error": str(error),
            "total_score": total,
            "percentage": percentage,
            "session_id": session_id,
        }), 503
    except LLMProviderError as error:
        logging.warning("MCQ feedback provider error: %s", error)
        return jsonify({
            "status": "error",
            "error": str(error),
            "total_score": total,
            "percentage": percentage,
            "session_id": session_id,
        }), 502
    except Exception:
        logging.exception("Could not save MCQ feedback")
        return jsonify({
            "status": "error",
            "error": "Could not save MCQ feedback",
            "total_score": total,
            "percentage": percentage,
            "session_id": session_id,
        }), 500

    return jsonify({
        "status": "success",
        "total_score": total,
        "percentage": percentage,
        "feedback": feedback,
        "session_id": session_id,
    })


@app.route("/transcribe", methods=["POST"])
def transcribe():
    uploaded_file = request.files.get("file")
    if uploaded_file is None or not uploaded_file.filename:
        return jsonify({"error": "Upload a WAV file in the 'file' field"}), 400
    if os.path.splitext(uploaded_file.filename)[1].lower() != ".wav":
        return jsonify({"error": "Only WAV audio files are supported"}), 400

    header = uploaded_file.stream.read(12)
    uploaded_file.stream.seek(0)
    if len(header) < 12 or header[:4] != b"RIFF" or header[8:12] != b"WAVE":
        return jsonify({"error": "The uploaded file is not a valid WAV file"}), 400

    try:
        with tempfile.TemporaryDirectory(prefix="vantagevr-transcribe-") as temp_dir:
            audio_path = os.path.join(temp_dir, "answer.wav")
            uploaded_file.save(audio_path)
            try:
                with wave.open(audio_path, "rb") as wav_file:
                    if wav_file.getnframes() == 0:
                        return jsonify({"error": "The uploaded WAV contains no audio"}), 422
            except (wave.Error, EOFError):
                return jsonify({"error": "The uploaded file is not a valid WAV file"}), 400
            transcript = transcribe_audio(audio_path)
    

            print("\n========== SPEECH TRANSCRIPTION ==========")
            print("Recognized text:", transcript)
            print("==========================================\n")
        return jsonify({"transcript": transcript})
    except ValueError as error:
        return jsonify({"error": str(error)}), 422
    except Exception:
        logging.exception("Speech transcription failed")
        return jsonify({"error": "Speech transcription failed"}), 503


@app.route("/evaluate_speaking", methods=["POST"])
def evaluate_speaking():
    data = request.get_json(silent=True)
    if not isinstance(data, dict):
        return jsonify({"error": "A JSON answer is required"}), 400

    question = data.get("question")
    transcript = data.get("transcript")
    if not isinstance(question, str) or not question.strip():
        return jsonify({"error": "question is required"}), 400
    if not isinstance(transcript, str) or not transcript.strip():
        return jsonify({"error": "transcript is required"}), 400

    try:
        feedback = evaluate_speaking_answer(
            question,
            transcript,
            data.get("domain", ""),
            data.get("difficulty", ""),
        )
        return jsonify({"feedback": feedback})
    except LLMConfigurationError as error:
        return jsonify({"error": str(error)}), 503
    except LLMProviderError as error:
        logging.warning("Speaking feedback provider error: %s", error)
        return jsonify({"error": str(error)}), 502


@app.route("/evaluate_speaking_summary", methods=["POST"])
def evaluate_speaking_summary_route():
    data = request.get_json(silent=True)
    answers = data.get("answers") if isinstance(data, dict) else None
    if not isinstance(answers, list) or not answers:
        return jsonify({"error": "At least one speaking answer is required"}), 400
    for answer in answers:
        if not isinstance(answer, dict) or any(
            not isinstance(answer.get(field), str) or not answer[field].strip()
            for field in ("question", "transcript")
        ):
            return jsonify({
                "error": "Each speaking answer requires its question and transcript"
            }), 400

    try:
        feedback = evaluate_speaking_summary(answers)
        return jsonify({"feedback": feedback})
    except LLMConfigurationError as error:
        return jsonify({"error": str(error)}), 503
    except LLMProviderError as error:
        logging.warning("Speaking summary provider error: %s", error)
        return jsonify({"error": str(error)}), 502



# ================= RUN =================
if __name__ == '__main__':
    app.run(host="0.0.0.0", port=5000, debug=True)