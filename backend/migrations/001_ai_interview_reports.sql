ALTER TABLE sessions ENGINE=InnoDB;
ALTER TABLE session_question_times ENGINE=InnoDB;

ALTER TABLE sessions
    ADD COLUMN mcq_score INT NULL,
    ADD COLUMN mcq_percentage DECIMAL(5, 2) NULL,
    ADD COLUMN mcq_feedback MEDIUMTEXT NULL,
    ADD COLUMN speaking_feedback MEDIUMTEXT NULL;

CREATE TABLE session_answers (
    id INT NOT NULL AUTO_INCREMENT,
    session_id INT NOT NULL,
    answer_type VARCHAR(16) NOT NULL,
    question_number INT NOT NULL,
    question_text TEXT NOT NULL,
    selected_answer TEXT NULL,
    correct_answer TEXT NULL,
    score INT NULL,
    audio_filename VARCHAR(255) NULL,
    transcript MEDIUMTEXT NULL,
    speaking_duration INT NULL,
    feedback_json MEDIUMTEXT NULL,
    PRIMARY KEY (id),
    KEY idx_session_answers_session_id (session_id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
