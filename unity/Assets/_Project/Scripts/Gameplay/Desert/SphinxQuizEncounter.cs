using System;
using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Desert
{
    [Serializable]
    public sealed class SphinxQuizQuestion
    {
        public string id, category, question, explanation, source;
        public bool answer;
    }

    [Serializable]
    internal sealed class SphinxQuizBank
    {
        public SphinxQuizQuestion[] questions;
    }

    [DefaultExecutionOrder(-100), RequireComponent(typeof(DesertCarpetController)), DisallowMultipleComponent]
    public sealed class SphinxQuizEncounter : MonoBehaviour
    {
        public enum QuizState { Waiting, Answering, Penalty, Cleared, Correct }
        [SerializeField] private TextAsset questionBank;
        [SerializeField, Min(1f)] private float approachDistance = 20f;
        [SerializeField, Range(1, 4)] private int firstPlayerSlot = 1;
        [SerializeField, Range(1, 4)] private int secondPlayerSlot = 2;
        [SerializeField] private SphinxPassageGate passageGate;

        public QuizState State { get; private set; }
        public SphinxQuizQuestion CurrentQuestion { get; private set; }
        public int RequestId { get; private set; }
        public int FirstPlayerSlot => firstPlayerSlot;
        public int SecondPlayerSlot => secondPlayerSlot;
        public DesertCarpetController Carpet => carpet;
        public bool? FirstAnswer { get; private set; }
        public bool? SecondAnswer { get; private set; }
        public float PenaltyRemaining => State == QuizState.Penalty ? Mathf.Max(0f, penaltyUntil - Time.time) : 0f;
        // Camera adapters request CIRCLE_O / ESCAPE_X for both 1-based slots on the main thread.
        // Cancel both requests on AnswersClosed; never treat quiz ESCAPE_X as an emergency escape.
        public event Action<SphinxQuizEncounter, int> AnswersRequested;
        public event Action<SphinxQuizEncounter, int> AnswersClosed;

        private DesertCarpetController carpet;
        private SphinxQuizQuestion[] questions;
        private bool requestOpen;
        private float penaltyUntil, feedbackUntil;
        private string feedback;
        private static int nextRequestId;
        private Font font;
        private GUIStyle questionStyle, caption, panelTitle, playerLabel;
        private Texture2D questionPanel, recognizedPanel, resultPanel;

        private void Awake()
        {
            carpet = GetComponent<DesertCarpetController>();
            if (firstPlayerSlot == secondPlayerSlot || questionBank == null)
            {
                Debug.LogError("Sphinx quiz needs a question bank and two different player slots.", this);
                enabled = false;
                return;
            }
            try { questions = JsonUtility.FromJson<SphinxQuizBank>(questionBank.text)?.questions; }
            catch (ArgumentException) { questions = null; }
            if (questions == null || questions.Length == 0 || Array.Exists(questions,
                q => q == null || string.IsNullOrWhiteSpace(q.id) || string.IsNullOrWhiteSpace(q.question)))
            {
                Debug.LogError("Sphinx quiz question bank is empty or invalid.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            carpet = GetComponent<DesertCarpetController>();
            if (passageGate == null) passageGate = Array.Find(UnityEngine.Object.FindObjectsByType<SphinxPassageGate>(), gate => gate.gameObject.scene == gameObject.scene && gate.Accepts(this));
            carpet.Restarted += ResetEncounter;
            ResetEncounter();
        }

        private void OnDisable()
        {
            if (carpet == null) return;
            carpet.Restarted -= ResetEncounter;
            ResetEncounter();
        }

        private void ResetEncounter()
        {
            CloseRequest();
            if (passageGate != null) passageGate.Withdraw(this);
            State = QuizState.Waiting;
            CurrentQuestion = null;
            FirstAnswer = SecondAnswer = null;
            feedbackUntil = penaltyUntil = 0;
            carpet.SetQuizHeld(false);
        }

        private void FixedUpdate()
        {
            // Once the race ends (or before it starts) the quiz closes its requests and panel, and does not reopen.
            if (carpet.IsRaceStopped) { if (State != QuizState.Waiting) ResetEncounter(); return; }
            if ((State == QuizState.Penalty || State == QuizState.Correct) && Time.time >= penaltyUntil) Release();
            if ((State != QuizState.Waiting && State != QuizState.Cleared) || !carpet.figureEight || carpet.Finished) return;
            float delta = Mathf.Repeat(carpet.CourseDistance - DesertLoopCourse.SphinxDistance
                + DesertLoopCourse.Length * .5f, DesertLoopCourse.Length) - DesertLoopCourse.Length * .5f;
            // Route distance covers both shoulders and keeps the two crossing levels separate.
            if (Mathf.Abs(delta) > approachDistance) return;
            if (passageGate == null) passageGate = Array.Find(UnityEngine.Object.FindObjectsByType<SphinxPassageGate>(), gate => gate.gameObject.scene == gameObject.scene && gate.Accepts(this));
            if (State == QuizState.Cleared)
            {
                if (passageGate != null) passageGate.GrantPassage(this);
                return;
            }
            if (passageGate != null) passageGate.Register(this);
            carpet.SetQuizHeld(true);
            CurrentQuestion = PickQuestion();
            State = QuizState.Answering;
            RequestAnswers();
        }

        private SphinxQuizQuestion PickQuestion()
        {
            var otherQuizzes = UnityEngine.Object.FindObjectsByType<SphinxQuizEncounter>();
            var available = Array.FindAll(questions, question => !Array.Exists(otherQuizzes,
                other => other != this && other.gameObject.scene == gameObject.scene
                    && other.CurrentQuestion != null && other.CurrentQuestion.id == question.id));
            return available[UnityEngine.Random.Range(0, available.Length)];
        }

        private void RequestAnswers()
        {
            CloseRequest();
            FirstAnswer = SecondAnswer = null;
            RequestId = ++nextRequestId;
            requestOpen = true;
            AnswersRequested?.Invoke(this, RequestId);
        }

        private void CloseRequest()
        {
            if (!requestOpen) return;
            requestOpen = false;
            AnswersClosed?.Invoke(this, RequestId);
        }

        // Returns true only for an accepted answer. Camera and keyboard follow the same path.
        public bool SubmitMotion(int requestId, int playerSlot, string motionCode)
        {
            if (!isActiveAndEnabled || State != QuizState.Answering || !requestOpen || requestId != RequestId) return false;
            if (motionCode != "CIRCLE_O" && motionCode != "ESCAPE_X") return false;
            bool answer = motionCode == "CIRCLE_O";
            if (playerSlot == firstPlayerSlot && !FirstAnswer.HasValue) FirstAnswer = answer;
            else if (playerSlot == secondPlayerSlot && !SecondAnswer.HasValue) SecondAnswer = answer;
            else return false;
            if (!FirstAnswer.HasValue || !SecondAnswer.HasValue) return true;
            CloseRequest();
            // A team answers together: if the two players disagree, the answer is wrong.
            bool agreed = FirstAnswer.Value == SecondAnswer.Value;
            bool correct = agreed && answer == CurrentQuestion.answer;
            if (!agreed)
            {
                feedback = "두 사람의 답이 달라서 땡!";
                feedbackUntil = Time.time + 5f;
            }
            GameAudio.Play(correct ? "QuizCorrect" : "QuizWrong");
            State = correct ? QuizState.Correct : QuizState.Penalty;
            penaltyUntil = Time.time + (correct ? 1f : 5f);
            return true;
        }

        private void Release()
        {
            State = QuizState.Cleared;
            if (passageGate != null) passageGate.GrantPassage(this);
            carpet.SetQuizHeld(false);
        }

        private void OnGUI()
        {
            if (State == QuizState.Waiting || State == QuizState.Cleared || carpet.IsRaceStopped) return;
            if (questionPanel == null)
            {
                questionPanel = Resources.Load<Texture2D>("Desert/QuizUI/Question");
                recognizedPanel = Resources.Load<Texture2D>("Desert/QuizUI/Recognized");
                resultPanel = Resources.Load<Texture2D>("Desert/QuizUI/Results");
                font = KoreanGuiFont.Create(42);
                questionStyle = Style(42);
                caption = Style(22);
                panelTitle = Style(32);
                panelTitle.normal.textColor = Color.black;
                playerLabel = Style(46);
                playerLabel.normal.textColor = Color.black;
            }
            if (!questionPanel || !recognizedPanel || !resultPanel) return;
            Rect viewport = carpet.HudRect;
            float scale = Mathf.Min(viewport.width * .88f / 840f, viewport.height * .46f / 480f);
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            int previousDepth = GUI.depth;
            GUI.matrix = Matrix4x4.TRS(new Vector3(viewport.x + (viewport.width - 840f * scale) * .5f,
                viewport.y + viewport.height * .13f, 0), Quaternion.identity, Vector3.one * scale);
            GUI.depth = -100;
            GUI.color = Color.white;
            bool result = State == QuizState.Correct || State == QuizState.Penalty;
            float sourceX = result ? (State == QuizState.Correct ? 40f : 890f) : (firstPlayerSlot == 1 ? 40f : 890f);
            DrawRegion(new Rect(0, 0, 840, 480), result ? resultPanel : questionPanel, new Rect(sourceX, 75, 840, 700));
            DrawRegion(new Rect(220, 19, 425, 42), result ? resultPanel : questionPanel,
                new Rect(sourceX + 240, 100, 350, 12));
            GUI.Label(new Rect(170, 14, 510, 54), "스핑크스의 수수께끼", panelTitle);
            if (result)
            {
                GUI.Label(new Rect(120, 405, 600, 50), (Time.time < feedbackUntil ? feedback + " · " : "")
                    + $"{Mathf.CeilToInt(Mathf.Max(0, penaltyUntil - Time.time))}초 후 출발", caption);
            }
            else
            {
                // Replace the example sentence with the live question using a text-free part of the supplied art.
                DrawRegion(new Rect(105, 160, 650, 130), questionPanel, new Rect(sourceX + 105, 275, 650, 45));
                questionStyle.fontSize = CurrentQuestion.question.Length > 55 ? 34 : 40;
                GUI.Label(new Rect(105, 156, 650, 140), CurrentQuestion.question, questionStyle);
                if (FirstAnswer.HasValue)
                    DrawRegion(new Rect(70, 470f * 480f / 700f, 340, 124f * 480f / 700f), recognizedPanel, new Rect(sourceX + 70, 545, 340, 124));
                if (SecondAnswer.HasValue)
                    DrawRegion(new Rect(435, 470f * 480f / 700f, 340, 124f * 480f / 700f), recognizedPanel, new Rect(sourceX + 435, 545, 340, 124));
                DrawPlayerLabel(170, sourceX, FirstAnswer.HasValue, firstPlayerSlot);
                DrawPlayerLabel(535, sourceX + 365, SecondAnswer.HasValue, secondPlayerSlot);
                // SphinxRaceInput keeps the keyboard answers on as a fallback, so the key hint is shown only when the
                // race itself runs on keyboard input; with the camera the players need the pose.
                var keyboard = GetComponent<SphinxQuizKeyboardInput>();
                var race = GetComponent<SphinxRaceInput>();
                bool keys = keyboard && keyboard.isActiveAndEnabled
                    && (!race || !race.router || race.router.MotionSourceComponent is FakeMotionSource);
                GUI.Label(new Rect(60, 415, 720, 50), Time.time < feedbackUntil ? feedback
                    : keys ? keyboard.Hint : "맞으면 머리 위로 O · 틀리면 가슴 앞에 X", caption);
            }
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
            GUI.depth = previousDepth;
        }

        private GUIStyle Style(int size) => new GUIStyle(GUI.skin.label)
        {
            font = font, fontSize = size, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
            wordWrap = true, normal = { textColor = new Color(1f, .94f, .79f) }
        };

        private void DrawPlayerLabel(float x, float sourceX, bool recognized, int slot)
        {
            DrawRegion(new Rect(x, 340, 150, 50), recognized ? recognizedPanel : questionPanel,
                new Rect(sourceX + 115, 566, 40, 70));
            GUI.Label(new Rect(x - 20, 332, 190, 65), slot + "P", playerLabel);
        }

        private static void DrawRegion(Rect target, Texture2D texture, Rect pixels)
        {
            GUI.DrawTextureWithTexCoords(target, texture, new Rect(pixels.x / 1774f,
                1f - pixels.yMax / 887f, pixels.width / 1774f, pixels.height / 887f));
        }
        private void OnDestroy() => KoreanGuiFont.Release(font);
    }
}
