using System.Collections;
using System.Collections.Generic;
using System;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[System.Serializable]

public class Option
{
    public string text;
    public int score;
}

[System.Serializable]
public class Question
{
    public string question;
    public List<Option> options;
    public int domain_id;
    public string domain;
    public int difficulty_level;
}

[System.Serializable]
public class QuestionList
{
    public List<Question> questions;
}
[System.Serializable]
public class MCQAnswerList
{
    public string username;
    public List<InterviewManager.MCQAnswer> answers;
}

[System.Serializable]
public class MCQFeedback
{
    public string overall_performance;
    public List<string> understood_concepts;
    public List<string> mistakes;
    public List<string> topics_to_revise;
    public List<string> actionable_suggestions;
}

[System.Serializable]
public class MCQSubmitResponse
{
    public string status;
    public string error;
    public int total_score;
    public float percentage;
    public int session_id;
    public MCQFeedback feedback;
}

[System.Serializable]
public class TranscriptionResponse
{
    public string transcript;
    public string error;
}

[System.Serializable]
public class SpeakingFeedback
{
    public string relevance;
    public string technical_correctness;
    public string completeness;
    public string clarity_and_structure;
    public string areas_for_improvement;
}

[System.Serializable]
public class SpeakingEvaluationResponse
{
    public SpeakingFeedback feedback;
    public string error;
}

[System.Serializable]
public class SpeakingAnswerData
{
    public string question;
    public string audio_filename;
    public string transcript;
    public int duration;
    public SpeakingFeedback feedback;
}

[System.Serializable]
public class SpeakingAnswersPayload
{
    public List<SpeakingAnswerData> answers;
}

[System.Serializable]
public class SpeakingSummary
{
    public string overall_performance;
    public List<string> strengths;
    public List<string> areas_for_improvement;
    public List<string> actionable_suggestions;
    public string evaluation_basis;
}

[System.Serializable]
public class SpeakingSummaryResponse
{
    public SpeakingSummary feedback;
    public string error;
}

[System.Serializable]
public class SessionSaveResponse
{
    public string status;
    public int session_id;
    public string error;
}

public class InterviewManager : MonoBehaviour
{
    private const int McqQuestionLimit = 5;
    private const int SpeakingQuestionLimit = 3;

    private bool isSpeaking = false;

    [Header("Interviewers")]
    public animationStateController[] interviewers;

    [Header("MCQ UI")]
    public GameObject mcqPanel;
    public TMP_Text questionText;
    public Button[] optionButtons;
    public Button startMCQButton;

    [Header("Result UI")]
    public GameObject resultPanel;
    public TMP_Text scoreText;
    public TMP_Text messageText;
    public Button restartButton;

    [Header("Speaking UI")]
    public Button startSpeakingButton;
    public Button startAnswerBtn;
    public Button stopAnswerBtn;
    private TMP_Text speakingQuestionText;

    [Header("Session Report UI")]
    public GameObject sessionPanel;
    public TMP_Text usernameText;
    public TMP_Text totalTimeText;
    public TMP_Text answersTimeText;

    private List<Question> mcqQuestions = new List<Question>();
    private int currentMCQ = 0;
    private int totalMCQScore = 0;

    [System.Serializable]
    public class MCQAnswer
    {
        public string question;
        public string selected_answer;
        public string correct_answer;
        public int score;
    }

    private List<MCQAnswer> mcqAnswers = new List<MCQAnswer>();

    private List<Question> speakingQuestions = new List<Question>();
    private int currentSpeaking = 0;
    private float answerStartRealtime;
    private List<int> speakingTimes = new List<int>();
    private int totalSpeakingDuration = 0;
    private List<SpeakingAnswerData> speakingAnswers = new List<SpeakingAnswerData>();
    private SpeakingSummary speakingSummary;

    private AudioClip recordingClip;
    private string microphoneDevice;
    private bool isRecording;
    private string pendingAudioPath;
    private int pendingAnswerDuration;

    private Button showFeedbackButton;
    private Button showInterviewReportButton;
    private GameObject reportPanel;
    private TMP_Text reportText;
    private TMP_Text operationStatusText;
    private string mcqFeedbackReport = "Feedback is not available yet.";
    private string interviewReport = "Interview report is not available yet.";

    private Coroutine speakCoroutine;
    private Coroutine speakingFlowCoroutine;

    string baseURL = "http://127.0.0.1:5000";
    private bool isFlowRunning = false;

    void Start()
    {
        GameData.mode = "";
        GameData.username = "guest";
        GameData.difficulty = "";
        GameData.selectedDomains.Clear();

        mcqPanel.SetActive(false);
        startMCQButton.gameObject.SetActive(true);
        startSpeakingButton.gameObject.SetActive(true);
        Debug.Log("Mode: " + GameData.mode);
        startAnswerBtn.gameObject.SetActive(false);
        stopAnswerBtn.gameObject.SetActive(false);
        resultPanel.SetActive(false);
        sessionPanel.SetActive(false);
        InitializeReportUI();

        startAnswerBtn.interactable = false;
        stopAnswerBtn.interactable = false;

        startAnswerBtn.onClick.AddListener(StartAnswer);
        stopAnswerBtn.onClick.AddListener(StopAnswer);
    }

    void OnDestroy()
    {
        if (isRecording && !string.IsNullOrEmpty(microphoneDevice))
            Microphone.End(microphoneDevice);
    }

    void InitializeReportUI()
    {
        Canvas canvas = resultPanel.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            Debug.LogError("Interview report UI requires a Canvas parent.");
            return;
        }

        GameObject questionObject = new GameObject(
            "SpeakingQuestionText",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        questionObject.layer = canvas.gameObject.layer;
        questionObject.transform.SetParent(canvas.transform, false);
        RectTransform questionRect = questionObject.GetComponent<RectTransform>();
        questionRect.anchorMin = new Vector2(0.5f, 0.5f);
        questionRect.anchorMax = new Vector2(0.5f, 0.5f);
        questionRect.anchoredPosition = new Vector2(0f, 461f);
        questionRect.sizeDelta = new Vector2(1800f, 200f);

        speakingQuestionText = questionObject.GetComponent<TextMeshProUGUI>();
        speakingQuestionText.font = questionText != null
            ? questionText.font
            : scoreText != null
                ? scoreText.font
                : null;
        speakingQuestionText.fontSize = 60f;
        speakingQuestionText.enableAutoSizing = true;
        speakingQuestionText.fontSizeMin = 36f;
        speakingQuestionText.fontSizeMax = 60f;
        speakingQuestionText.color = Color.white;
        speakingQuestionText.alignment = TextAlignmentOptions.Center;
        speakingQuestionText.textWrappingMode = TextWrappingModes.Normal;
        speakingQuestionText.margin = new Vector4(24f, 12f, 24f, 12f);
        speakingQuestionText.raycastTarget = false;
        questionObject.SetActive(false);

        GameObject panelObject = new GameObject(
            "InterviewReportPanel",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image)
        );
        panelObject.layer = canvas.gameObject.layer;
        panelObject.transform.SetParent(canvas.transform, false);
        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(1600f, 940f);
        panelObject.GetComponent<Image>().color = new Color(0.025f, 0.055f, 0.12f, 0.98f);
        reportPanel = panelObject;

        GameObject viewportObject = new GameObject(
            "ReportViewport",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(RectMask2D)
        );
        viewportObject.layer = canvas.gameObject.layer;
        viewportObject.transform.SetParent(reportPanel.transform, false);
        RectTransform viewportRect = viewportObject.GetComponent<RectTransform>();
        viewportRect.anchorMin = Vector2.zero;
        viewportRect.anchorMax = Vector2.one;
        viewportRect.offsetMin = new Vector2(28f, 90f);
        viewportRect.offsetMax = new Vector2(-28f, -28f);
        viewportObject.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
        viewportObject.GetComponent<Image>().raycastTarget = false;

        GameObject contentObject = new GameObject(
            "ReportText",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI),
            typeof(ContentSizeFitter)
        );
        contentObject.layer = canvas.gameObject.layer;
        contentObject.transform.SetParent(viewportObject.transform, false);
        RectTransform contentRect = contentObject.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.sizeDelta = Vector2.zero;

        reportText = contentObject.GetComponent<TextMeshProUGUI>();
        reportText.font = scoreText != null ? scoreText.font : null;
        reportText.fontSize = 34f;
        reportText.enableAutoSizing = true;
        reportText.fontSizeMin = 28f;
        reportText.fontSizeMax = 38f;
        reportText.color = Color.white;
        reportText.alignment = TextAlignmentOptions.TopLeft;
        reportText.textWrappingMode = TextWrappingModes.Normal;
        reportText.margin = new Vector4(18f, 14f, 18f, 24f);
        reportText.raycastTarget = false;
        ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scrollRect = reportPanel.AddComponent<ScrollRect>();
        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 36f;

        Button closeButton = CreateRuntimeButton(
            reportPanel.transform,
            "CloseReportButton",
            "Close",
            new Vector2(0f, 28f),
            new Vector2(220f, 60f)
        );
        closeButton.onClick.AddListener(() => reportPanel.SetActive(false));

        showFeedbackButton = CreateRuntimeButton(
            resultPanel.transform,
            "ShowFeedbackButton",
            "Show Feedback",
            new Vector2(0f, -430f),
            new Vector2(360f, 80f)
        );
        showFeedbackButton.onClick.AddListener(() => OpenReport(mcqFeedbackReport));
        showFeedbackButton.gameObject.SetActive(false);

        showInterviewReportButton = CreateRuntimeButton(
            sessionPanel.transform,
            "ShowInterviewReportButton",
            "View Interview Report",
            new Vector2(0f, -330f),
            new Vector2(520f, 80f)
        );
        showInterviewReportButton.onClick.AddListener(() => OpenReport(interviewReport));
        showInterviewReportButton.gameObject.SetActive(false);

        GameObject statusObject = new GameObject(
            "InterviewStatus",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        statusObject.layer = canvas.gameObject.layer;
        statusObject.transform.SetParent(canvas.transform, false);
        RectTransform statusRect = statusObject.GetComponent<RectTransform>();
        statusRect.anchorMin = new Vector2(0.5f, 0f);
        statusRect.anchorMax = new Vector2(0.5f, 0f);
        statusRect.anchoredPosition = new Vector2(0f, 90f);
        statusRect.sizeDelta = new Vector2(1400f, 90f);
        operationStatusText = statusObject.GetComponent<TextMeshProUGUI>();
        operationStatusText.font = scoreText != null ? scoreText.font : null;
        operationStatusText.fontSize = 26f;
        operationStatusText.color = Color.white;
        operationStatusText.alignment = TextAlignmentOptions.Center;
        operationStatusText.textWrappingMode = TextWrappingModes.Normal;
        operationStatusText.raycastTarget = false;
        statusObject.SetActive(false);

        reportPanel.SetActive(false);
    }

    Button CreateRuntimeButton(
        Transform parent,
        string objectName,
        string label,
        Vector2 position,
        Vector2 size
    )
    {
        GameObject buttonObject = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Button)
        );
        buttonObject.layer = parent.gameObject.layer;
        buttonObject.transform.SetParent(parent, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.5f, 0.5f);
        buttonRect.anchorMax = new Vector2(0.5f, 0.5f);
        buttonRect.anchoredPosition = position;
        buttonRect.sizeDelta = size;

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.08f, 0.3f, 0.55f, 1f);
        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = image;

        GameObject labelObject = new GameObject(
            "Label",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI)
        );
        labelObject.layer = parent.gameObject.layer;
        labelObject.transform.SetParent(buttonObject.transform, false);
        RectTransform labelRect = labelObject.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(8f, 6f);
        labelRect.offsetMax = new Vector2(-8f, -6f);
        TMP_Text labelText = labelObject.GetComponent<TextMeshProUGUI>();
        labelText.font = scoreText != null ? scoreText.font : null;
        labelText.text = label;
        labelText.fontSize = 26f;
        labelText.color = Color.white;
        labelText.alignment = TextAlignmentOptions.Center;
        labelText.raycastTarget = false;
        return button;
    }

    void OpenReport(string text)
    {
        if (reportPanel == null || reportText == null)
        {
            Debug.LogError("Interview report panel could not be created.");
            return;
        }

        reportText.text = string.IsNullOrWhiteSpace(text)
            ? "No feedback is available."
            : text;
        reportPanel.SetActive(true);
        reportPanel.transform.SetAsLastSibling();
    }

    void SetOperationStatus(string message, bool visible = true)
    {
        if (operationStatusText == null)
            return;

        operationStatusText.text = message;
        operationStatusText.gameObject.SetActive(visible && !string.IsNullOrEmpty(message));
    }

    animationStateController GetRandomInterviewer()
    {
        int index = UnityEngine.Random.Range(0, interviewers.Length);
        return interviewers[index];
    }

    // ================= MCQ =================
    public void StartMCQ()
    {
        if (speakingQuestionText != null)
            speakingQuestionText.gameObject.SetActive(false);

        startMCQButton.gameObject.SetActive(false);
        startSpeakingButton.gameObject.SetActive(false);
        StartCoroutine(GetMCQ());

        startAnswerBtn.gameObject.SetActive(false);
        stopAnswerBtn.gameObject.SetActive(false);
    }

    IEnumerator GetMCQ()
    {
        UnityWebRequest req = UnityWebRequest.Get(baseURL + "/get_mcq/python");
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("MCQ API Error: " + req.error);
            yield break;
        }

        string json = req.downloadHandler.text;
        string wrapped = "{\"questions\":" + json + "}";
        mcqQuestions = JsonUtility.FromJson<QuestionList>(wrapped).questions;
        mcqQuestions = mcqQuestions.GetRange(
            0,
            Mathf.Min(McqQuestionLimit, mcqQuestions.Count)
        );

        mcqPanel.SetActive(true);
        currentMCQ = 0;
        totalMCQScore = 0;
        mcqAnswers.Clear();
        ShowMCQQuestion();
    }

    void ShowMCQQuestion()
    {
        Question q = mcqQuestions[currentMCQ];
        questionText.text = q.question;

        if (speakCoroutine != null)
        {
            StopCoroutine(speakCoroutine);
        }

        SetOptionButtonsInteractable(false);
        speakCoroutine = StartCoroutine(SpeakAndEnableOptions(q.question));

        for (int i = 0; i < optionButtons.Length; i++)
        {
            int index = i;
            optionButtons[i].GetComponentInChildren<TMP_Text>().text = q.options[i].text;
            optionButtons[i].onClick.RemoveAllListeners();
            optionButtons[i].onClick.AddListener(() =>
                SelectMCQOption(q, index)
            );       
        }
    }

   
    void SelectMCQOption(Question q, int selectedIndex)
    {
        // Ignore clicks while TTS is running
        if (isSpeaking)
        {
            Debug.Log("Click ignored - TTS still playing");
            return;
        }

        Option selectedOption = q.options[selectedIndex];

        // Find the correct answer (highest score)
        Option correctOption = q.options[0];

        foreach (Option option in q.options)
        {
            if (option.score > correctOption.score)
            {
                correctOption = option;
            }
        }

        MCQAnswer answer = new MCQAnswer
        {
            question = q.question,
            selected_answer = selectedOption.text,
            correct_answer = correctOption.text,
            score = selectedOption.score
        };

        mcqAnswers.Add(answer);

        Debug.Log("MCQ ANSWER COLLECTED: " + JsonUtility.ToJson(answer));

        totalMCQScore += selectedOption.score;
        currentMCQ++;

        if (currentMCQ < mcqQuestions.Count)
        {
            ShowMCQQuestion();
        }
        else
        {
            mcqPanel.SetActive(false);

            if (speakCoroutine != null)
            {
                StopCoroutine(speakCoroutine);
            }

            foreach (var i in interviewers)
            {
                var src = i.GetComponent<AudioSource>();
                if (src != null && src.isPlaying)
                    src.Stop();
            }

            // Print all answers when MCQ finishes
            string answersJson = JsonUtility.ToJson(
                new MCQAnswerList { answers = mcqAnswers },
                true
            );

            Debug.Log("========== ALL MCQ ANSWERS ==========");
            Debug.Log(answersJson);
            Debug.Log("====================================");

            StartCoroutine(SubmitMCQAnswers());
            // Show result panel
            resultPanel.SetActive(true);
            showFeedbackButton.gameObject.SetActive(true);
            showFeedbackButton.interactable = true;
            mcqFeedbackReport = "Generating your personalized MCQ feedback...";

            scoreText.text = "Score: " + totalMCQScore + "/" + (mcqAnswers.Count * 4);

            int maxScore = mcqAnswers.Count * 4;
            if (totalMCQScore == maxScore)
                messageText.text = "Excellent!";
            else if (totalMCQScore >= maxScore * 0.75f)
                messageText.text = "Good!";
            else if (totalMCQScore >= maxScore * 0.5f)
                messageText.text = "Can do better!";
            else
                messageText.text = "Need to work harder!";
        }
    }

    public void RestartFromMCQ()
    {
        ReturnToModeSelection();
    }

    public void RestartFromInterview()
    {
        ReturnToModeSelection();
    }

    void ReturnToModeSelection()
    {
        totalMCQScore = 0;
        currentMCQ = 0;
        GameData.selectedDomains.Clear();
        GameData.difficulty = "";
        GameData.mode = "";
        GameData.username = "guest";
        GameData.openModePanel = false;
        SceneManager.LoadScene("interviewRoom");
    }

    // ================= SPEAKING =================
    public void StartSpeaking()
    {
        Debug.Log("START SPEAKING BUTTON CLICKED");
        startAnswerBtn.gameObject.SetActive(true);
        stopAnswerBtn.gameObject.SetActive(true);

        startAnswerBtn.interactable = false;
        stopAnswerBtn.interactable = false;

        startMCQButton.gameObject.SetActive(false);
        startSpeakingButton.gameObject.SetActive(false);

        StartCoroutine(GetSpeakingQuestions());
    }

    IEnumerator GetSpeakingQuestions()
    {
        speakingTimes.Clear();
        speakingAnswers.Clear();
        speakingSummary = null;
        totalSpeakingDuration = 0;
        savedSessionId = 0;
        sessionSaveError = "";
        SetOperationStatus("Loading interview questions...");

        // Build URL with domain and difficulty from GameData
        string url = baseURL + "/get_speaking";

        // Use the first selected domain (interview uses one domain at a time)
        if (GameData.selectedDomains != null && GameData.selectedDomains.Count > 0)
        {
            // Map difficulty string to DB integer
            int difficultyInt = 1;
            if (GameData.difficulty == "Medium") difficultyInt = 2;
            else if (GameData.difficulty == "Hard") difficultyInt = 3;

            // Build domain_ids as comma-separated: e.g. "1,3,5"
            string domainIds = string.Join(",", GameData.selectedDomains);

            url += "?domain_ids=" + domainIds + "&difficulty=" + difficultyInt;
        }

        UnityWebRequest req = UnityWebRequest.Get(url);
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError("Speaking API Error: " + req.error);
            SetOperationStatus("Could not load interview questions: " + req.error);
            yield break;
        }

        string json = req.downloadHandler.text;
        Debug.Log("RAW API RESPONSE: " + json);
        string wrapped = "{\"questions\":" + json + "}";

        speakingQuestions = JsonUtility.FromJson<QuestionList>(wrapped).questions;

        speakingQuestions = speakingQuestions.GetRange(
            0,
            Mathf.Min(SpeakingQuestionLimit, speakingQuestions.Count)
        );
        if (speakingQuestions.Count == 0)
        {
            SetOperationStatus("No speaking questions are available for this selection.");
            yield break;
        }

        currentSpeaking = 0;
        speakingTimes.Clear();
        SetOperationStatus("", false);

        PrepareSpeakingQuestion();
    }

    void PrepareSpeakingQuestion()
    {
        if (isFlowRunning)
        {
            Debug.LogWarning("FLOW BLOCKED - already running");
            return;
        }

        isFlowRunning = true;
       
        if (currentSpeaking >= speakingQuestions.Count)
        {
            Debug.Log("Speaking session complete.");
            if (speakingQuestionText != null)
                speakingQuestionText.gameObject.SetActive(false);

            StartCoroutine(FinishAfterAudio());

            // Hide buttons
            startMCQButton.gameObject.SetActive(false);
            startSpeakingButton.gameObject.SetActive(false);

            startAnswerBtn.gameObject.SetActive(false);
            stopAnswerBtn.gameObject.SetActive(false);
            startAnswerBtn.interactable = false;
            stopAnswerBtn.interactable = false;

            return;
        }

        Question q = speakingQuestions[currentSpeaking];
        if (speakingQuestionText != null)
        {
            speakingQuestionText.text = q.question;
            speakingQuestionText.gameObject.SetActive(true);
        }

        // ONLY CONTROL INTERACTABLE
        startAnswerBtn.interactable = false;
        stopAnswerBtn.interactable = false;

        speakingFlowCoroutine = StartCoroutine(HandleSpeakingFlow(q));

        Debug.Log("PLAYING QUESTION: " + currentSpeaking);
    }

    IEnumerator EndInterview()
    {
        string summaryError = "";
        if (speakingAnswers.Count > 0)
        {
            SetOperationStatus("Preparing your overall interview feedback...");
            SpeakingAnswersPayload summaryPayload = new SpeakingAnswersPayload
            {
                answers = speakingAnswers
            };
            byte[] summaryBytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(summaryPayload));
            UnityWebRequest summaryRequest = new UnityWebRequest(
                baseURL + "/evaluate_speaking_summary",
                "POST"
            );
            summaryRequest.uploadHandler = new UploadHandlerRaw(summaryBytes);
            summaryRequest.downloadHandler = new DownloadHandlerBuffer();
            summaryRequest.SetRequestHeader("Content-Type", "application/json");
            summaryRequest.timeout = 120;
            yield return summaryRequest.SendWebRequest();

            if (summaryRequest.result == UnityWebRequest.Result.Success)
            {
                SpeakingSummaryResponse response =
                    ParseResponse<SpeakingSummaryResponse>(
                        summaryRequest.downloadHandler.text
                    );
                if (response != null)
                    speakingSummary = response.feedback;
                if (speakingSummary == null)
                    summaryError = "The server returned invalid overall feedback.";
            }
            else
            {
                summaryError = "Overall feedback could not be generated: " +
                    GetRequestError(summaryRequest);
            }
            summaryRequest.Dispose();
        }
        else
        {
            summaryError = "No processed speaking answers are available.";
        }

        yield return StartCoroutine(SaveSession());

        sessionPanel.SetActive(true);
        showInterviewReportButton.gameObject.SetActive(true);

        usernameText.text = "User: " + GameData.username;

        int totalDuration = totalSpeakingDuration;
        int minutes = Mathf.FloorToInt(totalDuration / 60);
        int seconds = Mathf.FloorToInt(totalDuration % 60);
        totalTimeText.text = "Total Time: " + minutes + "m " + seconds + "s";

        string report = "";
        for (int i = 0; i < speakingTimes.Count; i++)
        {
            int t = speakingTimes[i];
            int qMin = Mathf.FloorToInt(t / 60);
            int qSec = Mathf.FloorToInt(t % 60);
            report += "Q" + (i + 1) + " :  " + qMin + "m " + qSec + "s\n";
        }

        answersTimeText.text = report;
        interviewReport = FormatSpeakingReport(summaryError);
        SetOperationStatus("", false);
        OpenReport(interviewReport);
    }

    string FormatSpeakingReport(string summaryError)
    {
        StringBuilder report = new StringBuilder();
        report.AppendLine("SPEAKING INTERVIEW REPORT");
        report.AppendLine("Duration: " + totalSpeakingDuration + " seconds");
        if (string.IsNullOrEmpty(sessionSaveError))
            report.AppendLine("Session saved with ID: " + savedSessionId);
        else
            report.AppendLine("Session was not saved: " + sessionSaveError);

        report.AppendLine();
        report.AppendLine("Overall feedback:");
        if (speakingSummary == null)
        {
            report.AppendLine(summaryError);
        }
        else
        {
            report.AppendLine(speakingSummary.overall_performance);
            AppendReportList(report, "Strengths", speakingSummary.strengths);
            AppendReportList(
                report,
                "Areas for improvement",
                speakingSummary.areas_for_improvement
            );
            AppendReportList(
                report,
                "Actionable suggestions",
                speakingSummary.actionable_suggestions
            );
            report.AppendLine();
            report.AppendLine(speakingSummary.evaluation_basis);
        }

        for (int i = 0; i < speakingAnswers.Count; i++)
        {
            SpeakingAnswerData answer = speakingAnswers[i];
            report.AppendLine();
            report.AppendLine("Question " + (i + 1) + ": " + answer.question);
            report.AppendLine("Transcript: " + answer.transcript);
            report.AppendLine(
                "Recording: " + answer.audio_filename + " (" + answer.duration + " seconds)"
            );
            report.AppendLine("Relevance: " + answer.feedback.relevance);
            report.AppendLine(
                "Technical correctness: " + answer.feedback.technical_correctness
            );
            report.AppendLine("Completeness: " + answer.feedback.completeness);
            report.AppendLine("Clarity and structure: " +
                answer.feedback.clarity_and_structure);
            report.AppendLine("Areas for improvement: " +
                answer.feedback.areas_for_improvement);
        }

        report.AppendLine();
        report.AppendLine(
            "Speaking feedback is based on transcripts; pronunciation and vocal delivery " +
            "were not evaluated."
        );
        return report.ToString();
    }

    private int savedSessionId;
    private string sessionSaveError = "";

    IEnumerator FinishAfterAudio()
    {
        bool anyPlaying;

        do
        {
            anyPlaying = false;

            foreach (var i in interviewers)
            {
                var src = i.GetComponent<AudioSource>();
                if (src != null && src.isPlaying)
                {
                    anyPlaying = true;
                    break;
                }
            }

            yield return null;

        } while (anyPlaying);

        yield return StartCoroutine(EndInterview());
    }
    IEnumerator HandleSpeakingFlow(Question q)
    {
        yield return StartCoroutine(Speak(q.question));

        startAnswerBtn.interactable = true;
        stopAnswerBtn.interactable = false;

        yield return null; //  IMPORTANT (1 frame buffer)

        isFlowRunning = false;
    }

    IEnumerator Speak(string text)
    {
        Debug.Log("START SPEAK");
        while (isSpeaking)
        {
            yield return null; // wait instead of skipping
        }

        isSpeaking = true;

        animationStateController selected = GetRandomInterviewer();

        foreach (var i in interviewers)
            i.isActiveInterviewer = false;

        selected.isActiveInterviewer = true;

        WWWForm form = new WWWForm();
        form.AddField("text", text);

        int index = System.Array.IndexOf(interviewers, selected);
        form.AddField("avatar_id", index);

        Debug.Log("Sending TTS text: " + text);

        UnityWebRequest req = UnityWebRequest.Post(baseURL + "/speak", form);
        yield return req.SendWebRequest();

        bool played = false;

        if (req.result != UnityWebRequest.Result.Success)
        {
            Debug.LogWarning("TTS Error: " + req.error);
        }
        else
        {
            string json = req.downloadHandler.text;
            var response = JsonUtility.FromJson<TTSResponse>(json);

            Debug.Log("Audio filename received: " + response.audio);

            if (!string.IsNullOrEmpty(response.audio))
            {
                yield return StartCoroutine(selected.PlayQuestionAudio(response.audio));
                played = true;
            }
        }

        // fallback delay if audio didn't play
        if (!played)
        {
            Debug.LogWarning("Fallback wait (audio failed)");
            yield return new WaitForSeconds(2f);
        }

        isSpeaking = false;
        Debug.Log("END SPEAK");
    }

    IEnumerator SpeakAndEnableOptions(string text)
    {
        yield return StartCoroutine(Speak(text));

        // Enable buttons AFTER speaking finishes
        SetOptionButtonsInteractable(true);
    }

    void SetOptionButtonsInteractable(bool state)
    {
        foreach (var btn in optionButtons)
        {
            btn.interactable = state;
        }
    }

    void StartAnswer()
    {
        if (isRecording || currentSpeaking >= speakingQuestions.Count)
            return;
        startAnswerBtn.interactable = false;
        stopAnswerBtn.interactable = false;
        StartCoroutine(BeginRecording());
    }

    void StopAnswer()
    {
        if (isFlowRunning)
        {
            Debug.LogWarning("Blocked: Flow still running");
            return;
        }
        if (isSpeaking)
        {
            Debug.LogWarning("Blocked: Still speaking");
            return;
        }

        if (!isRecording)
            return;

        int recordedSamples = Microphone.GetPosition(microphoneDevice);
        Microphone.End(microphoneDevice);
        isRecording = false;
        stopAnswerBtn.interactable = false;

        pendingAnswerDuration = Mathf.Max(
            1,
            Mathf.RoundToInt(Time.realtimeSinceStartup - answerStartRealtime)
        );

        if (recordingClip == null || recordedSamples <= 0)
        {
            recordingClip = null;
            startAnswerBtn.interactable = true;
            SetOperationStatus("No audio was recorded. Please try this question again.");
            return;
        }

        try
        {
            pendingAudioPath = SaveRecording(recordingClip, recordedSamples, currentSpeaking + 1);
        }
        catch (Exception error)
        {
            Debug.LogError("Could not save interview recording: " + error.Message);
            recordingClip = null;
            startAnswerBtn.interactable = true;
            SetOperationStatus("Could not save the recording. Please try again.");
            return;
        }

        recordingClip = null;
        startAnswerBtn.interactable = false;
        SetOperationStatus("Uploading and transcribing your answer...");
        StartCoroutine(ProcessSpeakingAnswer(speakingQuestions[currentSpeaking]));
    }

    IEnumerator BeginRecording()
    {
        if (!Application.HasUserAuthorization(UserAuthorization.Microphone))
        {
            yield return Application.RequestUserAuthorization(UserAuthorization.Microphone);
            if (!Application.HasUserAuthorization(UserAuthorization.Microphone))
            {
                startAnswerBtn.interactable = true;
                SetOperationStatus("Microphone permission was denied.");
                yield break;
            }
        }

        string[] devices = Microphone.devices;
        if (devices == null || devices.Length == 0)
        {
            startAnswerBtn.interactable = true;
            SetOperationStatus("No microphone is available on this device.");
            yield break;
        }

        microphoneDevice = devices[0];
        try
        {
            recordingClip = Microphone.Start(microphoneDevice, false, 600, 16000);
        }
        catch (Exception error)
        {
            Debug.LogError("Could not start microphone: " + error.Message);
            recordingClip = null;
            startAnswerBtn.interactable = true;
            SetOperationStatus("Could not start the microphone. Check its permissions and try again.");
            yield break;
        }

        if (recordingClip == null)
        {
            startAnswerBtn.interactable = true;
            SetOperationStatus("The microphone could not start recording.");
            yield break;
        }

        float startDeadline = Time.realtimeSinceStartup + 5f;
        while (Microphone.GetPosition(microphoneDevice) == 0 &&
               Time.realtimeSinceStartup < startDeadline)
        {
            yield return null;
        }

        if (Microphone.GetPosition(microphoneDevice) == 0)
        {
            Microphone.End(microphoneDevice);
            recordingClip = null;
            startAnswerBtn.interactable = true;
            SetOperationStatus("The microphone did not capture audio. Please check the device.");
            yield break;
        }

        answerStartRealtime = Time.realtimeSinceStartup;
        isRecording = true;
        startAnswerBtn.interactable = false;
        stopAnswerBtn.interactable = true;
        SetOperationStatus("Recording answer " + (currentSpeaking + 1) + "...");
    }

    string SaveRecording(AudioClip clip, int recordedSamples, int questionNumber)
    {
        string directory = Path.Combine(Application.persistentDataPath, "recordings");
        Directory.CreateDirectory(directory);

        string fileName = "question_" + questionNumber + "_" +
            DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" +
            Guid.NewGuid().ToString("N") + ".wav";
        string path = Path.Combine(directory, fileName);
        WriteWav(path, clip, recordedSamples);
        return path;
    }

    void WriteWav(string path, AudioClip clip, int recordedSamples)
    {
        int sampleFrames = Mathf.Clamp(recordedSamples, 0, clip.samples);
        if (sampleFrames == 0)
            throw new InvalidOperationException("The recording contains no samples.");

        int channels = clip.channels;
        float[] samples = new float[clip.samples * channels];
        if (!clip.GetData(samples, 0))
            throw new InvalidOperationException("Unity could not read microphone samples.");

        int sampleCount = sampleFrames * channels;
        int dataLength = sampleCount * sizeof(short);
        using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataLength);
            writer.Write(Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)channels);
            writer.Write(clip.frequency);
            writer.Write(clip.frequency * channels * sizeof(short));
            writer.Write((short)(channels * sizeof(short)));
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(dataLength);

            for (int i = 0; i < sampleCount; i++)
            {
                float value = Mathf.Clamp(samples[i], -1f, 1f);
                writer.Write((short)Mathf.RoundToInt(value * 32767f));
            }
        }
    }

    IEnumerator ProcessSpeakingAnswer(Question question)
    {
        string fileName = Path.GetFileName(pendingAudioPath);
        byte[] audioBytes = null;
        try
        {
            audioBytes = File.ReadAllBytes(pendingAudioPath);
        }
        catch (Exception error)
        {
            SetAnswerProcessingError("Could not read the saved recording: " + error.Message);
        }
        if (audioBytes == null)
            yield break;

        WWWForm upload = new WWWForm();
        upload.AddBinaryData("file", audioBytes, fileName, "audio/wav");
        UnityWebRequest transcriptionRequest = UnityWebRequest.Post(
            baseURL + "/transcribe",
            upload
        );
        transcriptionRequest.timeout = 180;
        yield return transcriptionRequest.SendWebRequest();

        if (transcriptionRequest.result != UnityWebRequest.Result.Success)
        {
            SetAnswerProcessingError(
                "Transcription failed: " + GetRequestError(transcriptionRequest)
            );
            transcriptionRequest.Dispose();
            yield break;
        }

        TranscriptionResponse transcription =
            ParseResponse<TranscriptionResponse>(transcriptionRequest.downloadHandler.text);
        transcriptionRequest.Dispose();
        if (transcription == null || string.IsNullOrWhiteSpace(transcription.transcript))
        {
            SetAnswerProcessingError("The server returned an empty transcript.");
            yield break;
        }

        SetOperationStatus("Evaluating your transcript...");
        SpeakingEvaluationRequest evaluation = new SpeakingEvaluationRequest
        {
            question = question.question,
            transcript = transcription.transcript,
            domain = !string.IsNullOrEmpty(question.domain)
                ? question.domain
                : question.domain_id > 0
                    ? question.domain_id.ToString()
                : string.Join(",", GameData.selectedDomains),
            difficulty = question.difficulty_level > 0
                ? question.difficulty_level.ToString()
                : GameData.difficulty
        };
        byte[] evaluationBytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(evaluation));
        UnityWebRequest evaluationRequest = new UnityWebRequest(
            baseURL + "/evaluate_speaking",
            "POST"
        );
        evaluationRequest.uploadHandler = new UploadHandlerRaw(evaluationBytes);
        evaluationRequest.downloadHandler = new DownloadHandlerBuffer();
        evaluationRequest.SetRequestHeader("Content-Type", "application/json");
        evaluationRequest.timeout = 120;
        yield return evaluationRequest.SendWebRequest();

        if (evaluationRequest.result != UnityWebRequest.Result.Success)
        {
            SetAnswerProcessingError(
                "Answer evaluation failed: " + GetRequestError(evaluationRequest)
            );
            evaluationRequest.Dispose();
            yield break;
        }

        SpeakingEvaluationResponse evaluationResponse =
            ParseResponse<SpeakingEvaluationResponse>(
                evaluationRequest.downloadHandler.text
            );
        evaluationRequest.Dispose();
        if (evaluationResponse == null || evaluationResponse.feedback == null)
        {
            SetAnswerProcessingError("The server returned invalid speaking feedback.");
            yield break;
        }

        speakingAnswers.Add(new SpeakingAnswerData
        {
            question = question.question,
            audio_filename = fileName,
            transcript = transcription.transcript,
            duration = pendingAnswerDuration,
            feedback = evaluationResponse.feedback
        });
        speakingTimes.Add(pendingAnswerDuration);
        totalSpeakingDuration += pendingAnswerDuration;
        currentSpeaking++;
        SetOperationStatus("", false);

        PrepareSpeakingQuestion();
    }

    [System.Serializable]
    public class SpeakingEvaluationRequest
    {
        public string question;
        public string transcript;
        public string domain;
        public string difficulty;
    }

    void SetAnswerProcessingError(string message)
    {
        Debug.LogError(message);
        startAnswerBtn.interactable = true;
        stopAnswerBtn.interactable = false;
        SetOperationStatus(
            message + " The recording was kept locally; retry this question to continue."
        );
    }

    string GetRequestError(UnityWebRequest request)
    {
        if (!string.IsNullOrEmpty(request.downloadHandler.text))
        {
            TranscriptionResponse error =
                ParseResponse<TranscriptionResponse>(request.downloadHandler.text);
            if (error != null && !string.IsNullOrEmpty(error.error))
                return error.error;
        }
        return request.error;
    }

    IEnumerator SaveSession()
    {
        SessionData session = new SessionData
        {
            username = GameData.username,
            duration = Mathf.RoundToInt(totalSpeakingDuration),
            times = speakingTimes.ToArray(),
            answers = speakingAnswers,
            overall_feedback = speakingSummary
        };

        string jsonData = JsonUtility.ToJson(session);
        Debug.Log("Saving speaking interview report.");

        UnityWebRequest req = new UnityWebRequest(baseURL + "/save_session", "POST");
        req.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(jsonData));
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            SessionSaveResponse response =
                ParseResponse<SessionSaveResponse>(req.downloadHandler.text);
            if (response != null && response.session_id > 0)
            {
                savedSessionId = response.session_id;
                sessionSaveError = "";
            }
            else
            {
                sessionSaveError = "The server did not confirm the saved session.";
                Debug.LogError(sessionSaveError);
            }
            Debug.Log("Total speaking time: " + totalSpeakingDuration);
        }
        else
        {
            sessionSaveError = GetRequestError(req);
            Debug.LogError("Session save failed: " + sessionSaveError);
        }
        req.Dispose();
    }

    IEnumerator SubmitMCQAnswers()
    {
        MCQAnswerList answerData = new MCQAnswerList
        {
            username = GameData.username,
            answers = mcqAnswers
        };

        string jsonData = JsonUtility.ToJson(answerData, true);

        Debug.Log("Sending MCQ answers to Flask:");
        Debug.Log(jsonData);

        UnityWebRequest req = new UnityWebRequest(
            baseURL + "/submit_score",
            "POST"
        );

        req.uploadHandler = new UploadHandlerRaw(
            System.Text.Encoding.UTF8.GetBytes(jsonData)
        );

        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");

        yield return req.SendWebRequest();

        if (req.result == UnityWebRequest.Result.Success)
        {
            Debug.Log("MCQ Flask Response: " + req.downloadHandler.text);
            MCQSubmitResponse response =
                ParseResponse<MCQSubmitResponse>(req.downloadHandler.text);
            if (response == null || response.feedback == null)
            {
                mcqFeedbackReport = "Feedback could not be read from the server response.";
                Debug.LogError(mcqFeedbackReport);
            }
            else
            {
                scoreText.text = "Score: " + response.total_score + "/" +
                    (mcqAnswers.Count * 4) + " (" + response.percentage.ToString("0.##") + "%)";
                mcqFeedbackReport = FormatMCQFeedback(response);
            }
        }
        else
        {
            Debug.LogError("MCQ Submit Error: " + req.error);
            Debug.LogError(req.downloadHandler.text);
            MCQSubmitResponse errorResponse =
                ParseResponse<MCQSubmitResponse>(req.downloadHandler.text);
            string persistenceMessage = errorResponse != null && errorResponse.session_id > 0
                ? "Your answers and score were saved as session " +
                    errorResponse.session_id + ". "
                : "";
            mcqFeedbackReport = persistenceMessage + "Feedback is unavailable. " +
                (errorResponse != null && !string.IsNullOrEmpty(errorResponse.error)
                    ? errorResponse.error
                    : req.error);
        }

        if (reportPanel != null && reportPanel.activeSelf)
            reportText.text = mcqFeedbackReport;
        else if (resultPanel.activeInHierarchy)
            OpenReport(mcqFeedbackReport);
        req.Dispose();
    }

    string FormatMCQFeedback(MCQSubmitResponse response)
    {
        StringBuilder report = new StringBuilder();
        report.AppendLine("MCQ RESULTS");
        report.AppendLine("Score: " + response.total_score + "/" + (mcqAnswers.Count * 4) +
            " (" + response.percentage.ToString("0.##") + "%)");
        if (response.session_id > 0)
            report.AppendLine("Session saved with ID: " + response.session_id);
        report.AppendLine();
        report.AppendLine(response.feedback.overall_performance);
        AppendReportList(report, "Concepts understood well", response.feedback.understood_concepts);
        AppendReportList(report, "Mistakes", response.feedback.mistakes);
        AppendReportList(report, "Topics to revise", response.feedback.topics_to_revise);
        AppendReportList(report, "Suggestions", response.feedback.actionable_suggestions);
        return report.ToString();
    }

    void AppendReportList(StringBuilder report, string heading, List<string> items)
    {
        report.AppendLine();
        report.AppendLine(heading + ":");
        if (items == null || items.Count == 0)
        {
            report.AppendLine("- None");
            return;
        }

        foreach (string item in items)
            report.AppendLine("- " + item);
    }

    T ParseResponse<T>(string json) where T : class
    {
        try
        {
            return JsonUtility.FromJson<T>(json);
        }
        catch (ArgumentException error)
        {
            Debug.LogWarning("Could not parse backend response: " + error.Message);
            return null;
        }
    }

    int GetTotalSpeakingDuration()
    {
        int total = 0;
        foreach (int t in speakingTimes)
            total += t;

        return total;
    }

    [System.Serializable]
    public class SessionData
    {
        public string username;
        public int duration;
        public int[] times;
        public List<SpeakingAnswerData> answers;
        public SpeakingSummary overall_feedback;
    }
}

[System.Serializable]
public class TTSResponse
{
    public string status;
    public string audio;
}