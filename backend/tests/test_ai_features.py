import io
import json
import os
import sys
import unittest
import wave
from types import SimpleNamespace
from unittest.mock import Mock, patch

from app import app
from mysql.connector.errors import ProgrammingError
from services import feedback_service, speech_recognition
from services.llm_client import (
    LLMConfigurationError,
    LLMProviderError,
    OpenAICompatibleLLMProvider,
    _parse_json_object,
)


MCQ_FEEDBACK = {
    "overall_performance": "Solid result.",
    "understood_concepts": ["Data types"],
    "mistakes": ["One selected option differed from the supplied correct answer."],
    "topics_to_revise": ["Data types"],
    "actionable_suggestions": ["Review the supplied answer explanations."],
}


class LLMClientTests(unittest.TestCase):
    @patch.dict(
        os.environ,
        {
            "LLM_API_BASE_URL": "https://llm.example/v1",
            "LLM_MODEL": "test-model",
            "LLM_API_KEY": "test-key",
        },
    )
    @patch("services.llm_client.urlopen")
    def test_requests_json_mode_and_parses_markdown_wrapped_feedback(self, urlopen):
        response_body = {
            "choices": [{
                "message": {
                    "content": '```json\n{"relevance":"Relevant"}\n```',
                },
            }],
        }
        urlopen.return_value.__enter__.return_value.read.return_value = (
            json.dumps(response_body).encode("utf-8")
        )

        result = OpenAICompatibleLLMProvider().generate_json("prompt", {})

        request = urlopen.call_args.args[0]
        request_body = json.loads(request.data.decode("utf-8"))
        self.assertEqual({"type": "json_object"}, request_body["response_format"])
        self.assertEqual({"relevance": "Relevant"}, result)

    def test_parses_text_blocks_in_openai_compatible_content(self):
        with patch.dict(
            os.environ,
            {
                "LLM_API_BASE_URL": "https://llm.example/v1",
                "LLM_MODEL": "test-model",
                "LLM_API_KEY": "test-key",
            },
        ), patch("services.llm_client.urlopen") as urlopen:
            response_body = {
                "choices": [{
                    "message": {
                        "content": [
                            {"type": "text", "text": '{"relevance":'},
                            {"type": "text", "text": '"Relevant"}'},
                        ],
                    },
                }],
            }
            urlopen.return_value.__enter__.return_value.read.return_value = (
                json.dumps(response_body).encode("utf-8")
            )

            result = OpenAICompatibleLLMProvider().generate_json("prompt", {})

        self.assertEqual({"relevance": "Relevant"}, result)

    def test_rejects_non_json_feedback(self):
        with self.assertRaisesRegex(LLMProviderError, "valid JSON"):
            _parse_json_object("I could not produce feedback.")


class FeedbackServiceTests(unittest.TestCase):
    @patch("services.feedback_service.get_llm_provider")
    def test_mcq_evaluation_receives_supplied_correct_answer(self, get_provider):
        provider = get_provider.return_value
        provider.generate_json.return_value = MCQ_FEEDBACK
        answer = {
            "question": "What is a tuple?",
            "selected_answer": "A mutable sequence",
            "correct_answer": "An immutable sequence",
            "score": 0,
        }

        result = feedback_service.evaluate_mcq_answers([answer])

        self.assertEqual(MCQ_FEEDBACK, result)
        payload = provider.generate_json.call_args.args[1]
        self.assertEqual(answer, payload["answers"][0])

    @patch("services.feedback_service.get_llm_provider")
    def test_speaking_evaluation_prompt_excludes_audio_delivery_claims(self, get_provider):
        provider = get_provider.return_value
        provider.generate_json.return_value = {
            "relevance": "Relevant",
            "technical_correctness": "Accurate",
            "completeness": "Complete",
            "clarity_and_structure": "Clear",
            "areas_for_improvement": "Add an example.",
        }

        feedback_service.evaluate_speaking_answer(
            "Explain a dictionary",
            "A dictionary stores key-value pairs.",
            "Python",
            "Beginner",
        )

        prompt = provider.generate_json.call_args.args[0]
        self.assertIn("Do not claim to", prompt)
        self.assertIn("pronunciation", prompt)


class SpeechRecognitionTests(unittest.TestCase):
    @patch("services.speech_recognition._get_model")
    def test_transcribe_audio_joins_recognized_segments(self, get_model):
        get_model.return_value.transcribe.return_value = (
            [type("Segment", (), {"text": " Hello "})(),
             type("Segment", (), {"text": "world."})()],
            object(),
        )

        self.assertEqual("Hello world.", speech_recognition.transcribe_audio("answer.wav"))

    @patch("services.speech_recognition._get_model")
    def test_transcribe_audio_rejects_empty_speech(self, get_model):
        get_model.return_value.transcribe.return_value = ([], object())

        with self.assertRaisesRegex(ValueError, "No speech"):
            speech_recognition.transcribe_audio("silence.wav")

    def test_whisper_model_is_loaded_once_with_cpu_int8(self):
        whisper_model = Mock(return_value=object())
        original_model = speech_recognition._model
        speech_recognition._model = None
        try:
            with patch.dict(
                sys.modules,
                {"faster_whisper": SimpleNamespace(WhisperModel=whisper_model)},
            ), patch.dict(os.environ, {"WHISPER_MODEL": "tiny"}):
                first = speech_recognition._get_model()
                second = speech_recognition._get_model()

            self.assertIs(first, second)
            whisper_model.assert_called_once_with(
                "tiny",
                device="cpu",
                compute_type="int8",
            )
        finally:
            speech_recognition._model = original_model


class ScoreRouteTests(unittest.TestCase):
    def setUp(self):
        app.config["TESTING"] = True
        self.client = app.test_client()

    @patch("app.save_mcq_feedback")
    @patch("app.evaluate_mcq_answers", return_value=MCQ_FEEDBACK)
    @patch("app.save_mcq_result", return_value=42)
    def test_submit_score_returns_persisted_score_and_structured_feedback(
        self, save_result, evaluate, save_feedback
    ):
        response = self.client.post(
            "/submit_score",
            json={
                "username": "candidate",
                "answers": [
                    {
                        "question": "What is a tuple?",
                        "selected_answer": "Immutable sequence",
                        "correct_answer": "Immutable sequence",
                        "score": 4,
                    },
                    {
                        "question": "What is a list?",
                        "selected_answer": "Mutable sequence",
                        "correct_answer": "Mutable sequence",
                        "score": 2,
                    },
                ],
            },
        )

        self.assertEqual(200, response.status_code)
        self.assertEqual(6, response.json["total_score"])
        self.assertEqual(75.0, response.json["percentage"])
        self.assertEqual(MCQ_FEEDBACK, response.json["feedback"])
        self.assertEqual(42, response.json["session_id"])
        save_result.assert_called_once()
        evaluate.assert_called_once()
        save_feedback.assert_called_once_with(42, MCQ_FEEDBACK)

    @patch("app.save_mcq_result")
    def test_submit_score_requires_supplied_correct_answer(self, save_result):
        response = self.client.post(
            "/submit_score",
            json={"answers": [{
                "question": "Question",
                "selected_answer": "Answer",
                "score": 4,
            }]},
        )

        self.assertEqual(400, response.status_code)
        save_result.assert_not_called()

    @patch("app.evaluate_mcq_answers", side_effect=LLMConfigurationError("missing config"))
    @patch("app.save_mcq_result", return_value=7)
    def test_submit_score_reports_feedback_configuration_error(
        self, save_result, evaluate
    ):
        response = self.client.post(
            "/submit_score",
            json={"answers": [{
                "question": "Question",
                "selected_answer": "Answer",
                "correct_answer": "Answer",
                "score": 4,
            }]},
        )

        self.assertEqual(503, response.status_code)
        self.assertEqual("error", response.json["status"])
        self.assertEqual(4, response.json["total_score"])
        self.assertIn("error", response.json)


class QuestionCountRouteTests(unittest.TestCase):
    def setUp(self):
        app.config["TESTING"] = True
        self.client = app.test_client()

    def test_get_mcq_returns_at_most_five_questions(self):
        questions = [
            {
                "question_text": "Question {}".format(index),
                "option_a": "A",
                "option_b": "B",
                "option_c": "C",
                "option_d": "D",
            }
            for index in range(8)
        ]
        connection = Mock()
        connection.cursor.return_value.fetchall.return_value = questions

        with patch("app.get_connection", return_value=connection), patch(
            "app.random.shuffle"
        ):
            response = self.client.get("/get_mcq/python")

        self.assertEqual(200, response.status_code)
        self.assertEqual(5, len(response.json))

    def test_get_speaking_returns_at_most_three_questions(self):
        questions = [
            {
                "question_text": "Question {}".format(index),
                "domain_id": 1,
                "difficulty_level": 1,
                "domain_name": "Python",
            }
            for index in range(8)
        ]
        connection = Mock()
        connection.cursor.return_value.fetchall.return_value = questions

        with patch("app.get_connection", return_value=connection), patch(
            "app.random.shuffle"
        ):
            response = self.client.get("/get_speaking")

        self.assertEqual(200, response.status_code)
        self.assertEqual(3, len(response.json))


class SpeechRoutesTests(unittest.TestCase):
    def setUp(self):
        app.config["TESTING"] = True
        self.client = app.test_client()

    def make_wav(self, frame_count):
        output = io.BytesIO()
        with wave.open(output, "wb") as wav_file:
            wav_file.setnchannels(1)
            wav_file.setsampwidth(2)
            wav_file.setframerate(16000)
            wav_file.writeframes(b"\x00\x00" * frame_count)
        return output.getvalue()

    def test_transcribe_accepts_multipart_wav_and_cleans_up_temporary_file(self):
        saved_path = []

        def fake_transcribe(path):
            self.assertTrue(os.path.isfile(path))
            saved_path.append(path)
            return "A dictionary stores key-value pairs."

        with patch("app.transcribe_audio", side_effect=fake_transcribe) as transcribe:
            response = self.client.post(
                "/transcribe",
                data={"file": (io.BytesIO(self.make_wav(160)), "question_1.wav")},
                content_type="multipart/form-data",
            )

        self.assertEqual(200, response.status_code)
        self.assertEqual(
            {"transcript": "A dictionary stores key-value pairs."},
            response.json,
        )
        self.assertTrue(transcribe.called)
        self.assertFalse(os.path.exists(saved_path[0]))

    def test_transcribe_rejects_empty_wav_audio(self):
        response = self.client.post(
            "/transcribe",
            data={"file": (io.BytesIO(self.make_wav(0)), "silent.wav")},
            content_type="multipart/form-data",
        )

        self.assertEqual(422, response.status_code)

    def test_transcribe_rejects_non_wav_upload(self):
        response = self.client.post(
            "/transcribe",
            data={"file": (io.BytesIO(b"audio"), "answer.mp3")},
            content_type="multipart/form-data",
        )

        self.assertEqual(400, response.status_code)

    @patch(
        "app.evaluate_speaking_answer",
        return_value={
            "relevance": "Relevant",
            "technical_correctness": "Accurate",
            "completeness": "Complete",
            "clarity_and_structure": "Clear",
            "areas_for_improvement": "Add an example.",
        },
    )
    def test_speaking_evaluation_returns_structured_feedback(self, evaluate):
        response = self.client.post(
            "/evaluate_speaking",
            json={
                "question": "Explain a dictionary.",
                "transcript": "It stores key-value pairs.",
                "domain": "Python",
                "difficulty": "Beginner",
            },
        )

        self.assertEqual(200, response.status_code)
        self.assertIn("technical_correctness", response.json["feedback"])
        evaluate.assert_called_once()


class SessionRouteTests(unittest.TestCase):
    def setUp(self):
        app.config["TESTING"] = True
        self.client = app.test_client()

    @patch("app.save_speaking_session", return_value=51)
    def test_save_session_confirms_persisted_interview_report(self, save_session):
        answer = {
            "question": "Explain a dictionary.",
            "audio_filename": "question_1_recording.wav",
            "transcript": "It stores key-value pairs.",
            "duration": 5,
            "feedback": {
                "relevance": "Relevant",
                "technical_correctness": "Accurate",
                "completeness": "Complete",
                "clarity_and_structure": "Clear",
                "areas_for_improvement": "Add an example.",
            },
        }
        response = self.client.post(
            "/save_session",
            json={
                "username": "candidate",
                "duration": 5,
                "times": [5],
                "answers": [answer],
                "overall_feedback": {"overall_performance": "Good."},
            },
        )

        self.assertEqual(200, response.status_code)
        self.assertEqual({"status": "saved", "session_id": 51}, response.json)
        save_session.assert_called_once()

    @patch("app.save_speaking_session")
    def test_save_session_explains_when_report_migration_is_missing(self, save_session):
        save_session.side_effect = ProgrammingError("Unknown column", errno=1054)
        with self.assertLogs(level="ERROR"):
            response = app.test_client().post(
                "/save_session",
                json={"answers": [], "times": [], "duration": 0},
            )

        self.assertEqual(503, response.status_code)
        self.assertIn("001_ai_interview_reports.sql", response.json["error"])
        self.assertIn("vantagevr", response.json["error"])
