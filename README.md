# VantageVR – Virtual Reality Interview Simulator

VantageVR is a Unity VR interview simulator backed by a Flask API and MySQL. It delivers interview questions with text-to-speech (TTS), records spoken answers, and provides AI-generated feedback.

The application starts directly in guest mode; no login or profile setup is required.

For demonstration purposes, the project is currently executed on a PC environment.

---

## 🚀 Tech Stack

**Frontend:**

- Unity (C#)

**Backend:**

- Python (Flask API)
- MySQL (via WAMP Server)
- `mysql-connector-python`

**Audio:**

- `pyttsx3` (Text-to-Speech)

---

## ✨ Project Features

### 1. Interview Mode

- The user answers up to three speaking questions.
- Questions are delivered to the user via Text-to-Speech (TTS).
- A transcript-based session report is generated at the end.

### 2. MCQ Mode

- The user answers up to five questions.
- The final score and personalized AI feedback are displayed in Unity.

---

## 📂 Project Structure

```
backend/
│
├── app.py
├── db_config.py
├── requirements.txt
│
├── routes/
│   ├── interview_routes.py
│   ├── mcq_routes.py
│   ├── score_routes.py
│   └── session_routes.py
│
├── services/
│   ├── question_service.py
│   ├── scoring_service.py
│   ├── session_service.py
│   └── tts_engine.py
│
├── audio/ (optional)
└── venv/
```

---

## 🛠️ Setup and Installation

### 1. Database Setup (WAMP Server)

1.  Start **WAMP Server** and wait for the icon to turn **GREEN**.
2.  Open your web browser and navigate to `http://localhost/phpmyadmin`.
3.  Create or select the `vantagevr` database.
4.  Import the provided `csd056.sql` dump into the `vantagevr` database.
5.  Ensure the following tables exist:
    - `user`
    - `domain`
    - `question`
    - `sessions`
    - `session_question_times`
6. If `backend/.env` does not already exist, copy `backend/.env.example` to
   `backend/.env`; otherwise merge the required settings below into it. Set the MySQL
   credentials. The report migration adds the answer-level persistence table described
   below.

### 2. Dependency Installation

Before running the backend server, make sure to install the required Python packages.

1. Open a terminal in the `backend` folder.
2. Create and activate the backend virtual environment, then install dependencies:
   ```bash
   python -m venv .venv
   .venv\Scripts\activate
   python -m pip install -r requirements.txt
   ```
   `faster-whisper` downloads the configured Whisper model the first time it is used.
3. Copy `.env.example` to `.env` and configure the database, Unity project path, and LLM
   settings described below. Keep `.env` local; it is excluded from Git.

### 3. AI feedback and speech configuration

Set these variables in `backend/.env`:

| Variable | Purpose |
| --- | --- |
| `DB_HOST`, `DB_USER`, `DB_PASSWORD`, `DB_NAME` | MySQL connection; `DB_NAME` defaults to `vantagevr`. |
| `UNITY_PROJECT_PATH` | Unity project root used by the existing TTS service. |
| `LLM_API_BASE_URL` | Base URL for an OpenAI-compatible chat-completions API, without `/chat/completions` (or include the full path). |
| `LLM_MODEL` | Model identifier accepted by that API. |
| `LLM_API_KEY` | Server-side API key. Never put this in Unity or a client build. |
| `WHISPER_MODEL` | `faster-whisper` model name; defaults to `base`. Recognition runs on CPU with `int8`. |

The LLM integration uses a provider interface and an OpenAI-compatible adapter. Configure
any provider that implements the `POST /chat/completions` request/response format. The
backend reports missing configuration rather than returning invented feedback.

The existing MCQ question schema does not store a separate answer key. To preserve the
current behavior, Unity supplies the option with the highest returned score as
`correct_answer` (the current scoring convention assigns option scores 4, 2, 0, and 0).
The evaluator uses that supplied field and does not create its own answer key.

### 4. Database migration for reports

After importing `csd056.sql` into `vantagevr`, select that database and run
`backend/migrations/001_ai_interview_reports.sql` once. It adds MCQ score/feedback columns
to `sessions`, creates `session_answers` for question-level MCQ and speaking data, and
converts the session tables to InnoDB so report writes can be committed together.
The existing `sessions` and `session_question_times` tables continue to store session
timestamps and durations. For example, from the repository root with the MySQL client on
`PATH`, run:

```powershell
cmd /c "mysql -u root -p vantagevr < backend\migrations\001_ai_interview_reports.sql"
```

Alternatively, select `vantagevr` in phpMyAdmin, choose **Import**, select that migration
file, and click **Go**. Apply this migration once to the database named by `DB_NAME` in
`backend/.env`; the default is `vantagevr`.

### 5. Backend checks

From `backend/`, run the focused API/service tests:
   ```powershell
   .\.venv\Scripts\python.exe -m unittest discover -s tests
   ```

These tests mock database/LLM interactions. They do not replace a live MySQL, configured
LLM provider, microphone, or Whisper-model integration check.

For the full manual flow, start MySQL and Flask, then run the Unity scene in Play mode.
The MCQ flow asks up to five questions; the speaking interview asks up to three. Complete
MCQ and use **Show Feedback**. In interview mode, allow microphone access, record and stop
each answer, and wait for transcription and answer evaluation before continuing. At the end,
the detailed interview report opens automatically and remains available through **View
Interview Report**. The report displays the saved session ID when the backend confirms
persistence. Check `sessions` and `session_answers` in MySQL to verify the stored scores,
transcripts, filenames, durations, and feedback.

If dependency installation needs to be performed separately, use:
   ```bash
   python -m pip install flask flask-cors mysql-connector-python pyttsx3 python-dotenv faster-whisper
   ```

---

## ▶️ How to Run the Project

Follow these steps in order:

### Step 1: Start the Database

- Launch **WAMP Server** and ensure its status icon is **GREEN**.

### Step 2: Apply report migration and start the Backend Server

1. Apply `migrations/001_ai_interview_reports.sql` to `vantagevr` if it has not already been applied.
2. Open a terminal in the `backend` folder and activate the virtual environment:
    ```bash
    .venv\Scripts\activate
    ```
3. Ensure `backend/.env` is configured, then run the Flask application:
    ```bash
    python app.py
    ```
4.  Confirm that the server is running by visiting `http://127.0.0.1:5000` in your browser.

### Step 3: Run the Unity Application

1.  Open the Unity project or navigate to the Unity Build folder. The first scene is `interviewRoom`, with login disabled.
2.  In Unity, open `Assets/Scenes/interviewRoom.unity` and press **Play**, or double-click `VantageVR.exe` in the build folder.
3.  Choose MCQ or Speaking from the two start buttons; the interviewers are visible in guest mode.

---

## 🔌 API Endpoints

### Interview

- `POST /interview`: Fetch questions for an interview session.
- `POST /session`: Save the interview session details.
- `POST /save_session`: Persist speaking questions, transcripts, feedback, and durations.
- `POST /transcribe`: Upload a multipart WAV file in the `file` field and receive its transcript.
- `POST /evaluate_speaking`: Evaluate one question and transcript.
- `POST /evaluate_speaking_summary`: Generate an overall transcript-based speaking summary.

### MCQ

- `GET /start-mcq`: Start a new MCQ round.
- `POST /next-mcq`: Get the next adaptive question.
- `POST /calculate_score`: Calculate and save the final score.
- `POST /submit_score`: Persist question-wise answers, calculate score/percentage, and return structured AI feedback.

---

## Control Flow

```
User → Unity guest mode
  ↓
Flask Backend
  ↓
MySQL Database
```

---

## ✅ Testing Checklist

- [ ] WAMP server is running.
- [ ] Database has been imported correctly.
- [ ] Unity opens directly to the MCQ/Speaking menu with the interviewer scene visible.
- [ ] Backend Flask server is running.
- [ ] Questions are loading properly in the application.
- [ ] The MCQ flow asks up to five questions and shows AI feedback.
- [ ] The speaking flow asks up to three questions and shows the transcript-based report.
- [ ] Text-to-Speech audio is working.
- [ ] Score calculation is correct.
- [ ] Session report is generated successfully.
- [ ] MCQ `/submit_score` returns score, percentage, and structured feedback.
- [ ] A microphone answer is saved as a WAV under Unity's `persistentDataPath/recordings`.
- [ ] WAV upload returns a transcript and per-answer speaking feedback.
- [ ] Speaking report and question-level answers are saved in MySQL.

---

## 🧑‍💻 Author Contribution

**Backend Development:**

- Database design and schema (MySQL)
- Flask API development for all features
- Implementation of the adaptive MCQ logic
- Integration of the Text-to-Speech engine
- Session management and reporting
- Designed and implemented the modular backend architecture

---

## ⚠️ Important Notes

- Always start the services in this order: **Database → Backend → Application**.
- WAMP Server must be running for the MySQL database.
- The backend server must be running before you launch the Unity application.
- Do not delete the `VantageVR_Data` folder, as it is required by the executable.
- Keep all build files (`.exe`, `_Data` folder) in the same directory.

---

## 📝 License

This project is licensed under the Creative Commons CC0 1.0 Universal License - see the [LICENSE](LICENSE) file for details.
