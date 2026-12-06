import json
from datetime import datetime

import mysql.connector

from db_config import DB_CONFIG


def _connect():
    return mysql.connector.connect(**DB_CONFIG)


def _insert_answers(cursor, session_id, answers, answer_type):
    for index, answer in enumerate(answers, start=1):
        feedback = answer.get("feedback")
        cursor.execute(
            """
            INSERT INTO session_answers
                (session_id, answer_type, question_number, question_text,
                 selected_answer, correct_answer, score, audio_filename,
                 transcript, speaking_duration, feedback_json)
            VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s)
            """,
            (
                session_id,
                answer_type,
                index,
                answer.get("question"),
                answer.get("selected_answer"),
                answer.get("correct_answer"),
                answer.get("score"),
                answer.get("audio_filename"),
                answer.get("transcript"),
                answer.get("duration"),
                json.dumps(feedback, ensure_ascii=False) if feedback else None,
            ),
        )


def save_mcq_result(username, total_score, percentage, answers):
    connection = _connect()
    try:
        cursor = connection.cursor()
        try:
            cursor.execute(
                """
                INSERT INTO sessions
                    (username, duration, created_at, mcq_score, mcq_percentage)
                VALUES (%s, %s, %s, %s, %s)
                """,
                (username, 0, datetime.now(), total_score, percentage),
            )
            session_id = cursor.lastrowid
            _insert_answers(cursor, session_id, answers, "mcq")
            connection.commit()
            return session_id
        finally:
            cursor.close()
    finally:
        connection.close()


def save_mcq_feedback(session_id, feedback):
    connection = _connect()
    try:
        cursor = connection.cursor()
        try:
            cursor.execute(
                "UPDATE sessions SET mcq_feedback = %s WHERE id = %s",
                (json.dumps(feedback, ensure_ascii=False), session_id),
            )
            connection.commit()
        finally:
            cursor.close()
    finally:
        connection.close()


def save_speaking_session(data):
    connection = _connect()
    try:
        cursor = connection.cursor()
        try:
            cursor.execute(
                """
                INSERT INTO sessions
                    (username, duration, created_at, speaking_feedback)
                VALUES (%s, %s, %s, %s)
                """,
                (
                    data.get("username", "Unknown"),
                    int(data.get("duration", 0)),
                    datetime.now(),
                    (
                        json.dumps(data["overall_feedback"], ensure_ascii=False)
                        if data.get("overall_feedback")
                        else None
                    ),
                ),
            )
            session_id = cursor.lastrowid

            for index, duration in enumerate(data.get("times", []), start=1):
                cursor.execute(
                    """
                    INSERT INTO session_question_times
                        (session_id, question_number, duration)
                    VALUES (%s, %s, %s)
                    """,
                    (session_id, index, float(duration)),
                )

            _insert_answers(cursor, session_id, data.get("answers", []), "speaking")
            connection.commit()
            return session_id
        finally:
            cursor.close()
    finally:
        connection.close()
