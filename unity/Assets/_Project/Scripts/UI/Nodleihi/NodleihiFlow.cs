using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Noddsay.Core;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.Characters;
using Noddsay.Nodleihi.UI;
using Noddsay.UI.Flow;
using Noddsay.UI.Flow.Services;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Noddsay.Nodleihi
{
    /// <summary>
    /// Product front end: title, selection, tutorial, camera check, race HUD and result on one canvas.
    /// It shows real state and forwards user intent. Physics, item pickup, checkpoints and the finish rule live in
    /// the stage (<see cref="RaceSession"/>); account/content/round state lives in <see cref="MatchService"/>;
    /// motion input reaches the boats only through the stage's <see cref="VisionInputRouter"/>.
    /// </summary>
    public sealed partial class NodleihiFlow : MonoBehaviour
    {
        [Header("App")]
        public RiverStage river;
        public StageCatalog stages;
        public GameRules rules;
        [Tooltip("Shared, boat-relative opening camera choreography. Required before a race can start.")]
        public RaceIntroSettings raceIntroSettings;
        [Tooltip("Team-local translucent guidance observing the stage's existing motion requests.")]
        public RaceMotionGuideOverlay raceMotionGuide;
        public RaceWrongWayHud raceWrongWay;
        [Tooltip("Team-local \"under attack\" banner and edge flash when an attack item lands (presentation only).")]
        public RaceAttackAlert raceAttackAlert;
        public RaceIntroDirector RaceIntro => raceIntro;
        private RaceIntroDirector raceIntro;
        private Coroutine countdownRoutine;
        private bool autoStartAttempted;
        [Tooltip("Used when the Frontend runs without Bootstrap (editor). Keyboard is accepted only in the editor/development builds.")]
        public MotionInputMode editorInputMode = MotionInputMode.Keyboard;
        [Tooltip("Shared countdown/start presentation. The flow remains the owner of race start timing.")]
        public RaceStartSignalView raceStartSignal;
        public NodleihiPage startPage = NodleihiPage.Title;

        public NodleihiSession Session { get; private set; }
        public MatchService Service { get; private set; }
        public MatchSession Match => Service.Match;
        public NodleihiPage Current { get; private set; }
        public bool IsOffline => Service == null || !Service.UseServerAuth;
        public RaceSession Race => river && river.Root ? river.Root.Race : null;
        public RaceStageRoot Stage => river ? river.Root : null;
        public VisionInputRouter Router => Stage ? Stage.Router : null;
        public float Elapsed => Race ? Race.Elapsed : 0f;
        public bool RaceRunning => Race && Race.IsRacing;
        public bool StageReady => stageReady;
        public int PhotoCount => photos.Count;
        public bool KeyboardInput => Stage && Stage.IsKeyboardInput;

        private MatchService offlineService;
        private readonly bool[] ready = new bool[4];
        private readonly int[] pendingRequests = new int[4];
        private readonly List<Texture2D> photos = new List<Texture2D>();
        private readonly List<int> photoTeams = new List<int>();
        private RenderTexture videoTexture;
        private int pageVersion, selectedStage;
        private int editingPlayer = -1;
        private float noticeUntil;
        private bool countdown, stageReady, contentLoaded, contentLoading;
        public bool IsStartCountdown => countdown;
        private string contentError;
        private Coroutine stageLoad;
        private CancellationTokenSource pageLifetime;
        public static readonly string[] MotionCodes = { "ROW", "ROW_BACK", "ESCAPE_X", "BOW", "CROC_CLAP" };
        private static readonly string[] MotionNames = { "앞으로 노 젓기", "뒤로 노 젓기", "X 표시", "숙이기", "악어 동작" };
        private static readonly string[] MotionHints = { "두 손을 모아 내가 앉은 쪽에서 뒤로 당겨요", "두 손을 모아 내가 앉은 쪽에서 앞으로 밀어요", "두 팔을 가슴 앞에서 교차해 주세요", "상체를 낮춰 장애물 아래로 지나가요", "두 팔을 악어 입처럼 벌렸다 모아주세요" };
        public const int EncounterTutorialStep = 4;
        public const string SphinxStepName = "TutorialStepSphinx";
        private const string SphinxMotionName = "스핑크스 동작";
        private const string SphinxMotionHint = "스핑크스를 만나면 두 사람이 같은 답을 O·X 동작으로 보여 줘요";
        private const int ReadyWindowMs = 15000;
        private readonly List<Action> unbind = new List<Action>();
        private readonly Dictionary<(NodleihiPage, Type, string), Component> uiCache = new Dictionary<(NodleihiPage, Type, string), Component>();
        private readonly Dictionary<(NodleihiPage, string), TMP_Text> labelCache = new Dictionary<(NodleihiPage, string), TMP_Text>();

        private void Awake()
        {
            var match = new MatchSession();
            // The product starts without an account. Local catalogs remain available in every input mode.
            offlineService = new MatchService(new MockAuthService(), false, true, match);
            Service = offlineService;
            Session = new NodleihiSession(match);
            if (stages == null || stages.Count == 0) Debug.LogError("[Nodleihi] Stage catalog is empty: assign Settings/Stages/StageCatalog.", this);
            DisableLegacyAccountPage(pages[(int)NodleihiPage.Login]);
            EnsureOptionsControls(optionsPanel);
            Wire();
        }
        private void Start()
        {
            Navigate(startPage);
            if (startPage == NodleihiPage.Title) GetComponent<NodleihiOpeningVideo>()?.Play();
        }

        private void Wire()
        {
            if (frontendSettings)
            {
                frontendSettings.TutorialRequested += OpenSettingsTutorial;
                frontendSettings.HomeRequested += OpenSettingsHome;
                unbind.Add(() =>
                {
                    if (!frontendSettings) return;
                    frontendSettings.TutorialRequested -= OpenSettingsTutorial;
                    frontendSettings.HomeRequested -= OpenSettingsHome;
                });
            }
            Bind(NodleihiPage.Title, "Start", () => Navigate(NodleihiPage.Character));
            Bind(NodleihiPage.Title, "Ranking", OpenRanking);
            if (HasRankingPage) Bind(NodleihiPage.Ranking, "Back", () => Navigate(NodleihiPage.Title));
            for (int i = 0; i < 8; i++) { int c = i; Bind(NodleihiPage.Character, "Card" + i, () => SelectCharacter(c)); }
            for (int i = 0; i < 4; i++)
            {
                int p = i;
                Bind(NodleihiPage.Character, "Slot" + p, () => EditCharacter(p));
                Bind(NodleihiPage.Camera, "Ready" + p, () => DevPerform(p));
            }
            Bind(NodleihiPage.Character, "Random", RandomizeCharacters);
            Bind(NodleihiPage.Character, "Map", BeginCharacterMapNavigation);
            Bind(NodleihiPage.Character, "Back", () => Navigate(NodleihiPage.Title));
            Bind(NodleihiPage.Map, "Back", () => Navigate(NodleihiPage.Character));
            WireMapPresentation();
            Bind(NodleihiPage.Map, "Begin", PrepareMatch);
            tutorialPresentation.PreviousRequested += PreviousTutorial;
            tutorialPresentation.NextRequested += NextTutorial;
            tutorialPresentation.SkipRequested += SkipTutorial;
            unbind.Add(() =>
            {
                if (!tutorialPresentation) return;
                tutorialPresentation.PreviousRequested -= PreviousTutorial;
                tutorialPresentation.NextRequested -= NextTutorial;
                tutorialPresentation.SkipRequested -= SkipTutorial;
            });
            Bind(NodleihiPage.Camera, "Back", () => Navigate(NodleihiPage.Tutorial));
            Bind(NodleihiPage.Camera, "CheckPractice", DevConfirmAll);
            Bind(NodleihiPage.Camera, "StartRace", StartCountdown);
            for (int t = 0; t < 2; t++)
            {
                int team = t;
                Bind(NodleihiPage.Race, "Sos" + t, () => { if (Race) Race.RequestEscape(team); });
                // Any held slot asks the stage to spend the oldest item; the effect, consumption and refusal are decided there.
                for (int i = 0; i < RaceItems.MaximumHeld; i++)
                    raceItemSlots[team * RaceItems.MaximumHeld + i].onClick.AddListener(() => UseItem(team));
            }
            Bind(NodleihiPage.Result, "Retry", RetryRound);
            Bind(NodleihiPage.Result, "Home", ReturnToSelection);
            foreach (var album in pages[(int)NodleihiPage.Result].GetComponentsInChildren<ResultTeamMediaView>(true))
                album.Saved += message => { if (message.StartsWith("저장하지 못")) Notify(message); };
            foreach (var b in optionsPanel.GetComponentsInChildren<Button>(true))
            {
                if (b.name == "Mute") b.onClick.AddListener(ToggleSound);
                if (b.name == "Close") b.onClick.AddListener(() => optionsPanel.SetActive(false));
                if (b.name == "Practice") b.onClick.AddListener(ToggleInputMode);
            }
        }
        private void OpenSettingsTutorial() { Session.tutorialStep = 0; Navigate(NodleihiPage.Tutorial); }
        private void OpenSettingsHome() => Navigate(NodleihiPage.Title);
        private void Bind(NodleihiPage p, string name, Action action)
        {
            var button = TryFind<Button>(p, name);
            if (!button) { Debug.LogWarning("[Nodleihi] Button missing on " + p + ": " + name, this); return; }
            UnityEngine.Events.UnityAction listener = () => action();
            button.onClick.AddListener(listener); unbind.Add(() => { if (button) button.onClick.RemoveListener(listener); });
        }
        public T Find<T>(NodleihiPage p, string name) where T : Component
        {
            var found = TryFind<T>(p, name);
            if (!found) throw new InvalidOperationException("Missing UI element on " + p + ": " + name);
            return found;
        }
        public T TryFind<T>(NodleihiPage p, string name) where T : Component
        {
            var key = (p, typeof(T), name);
            if (uiCache.TryGetValue(key, out var cached) && cached) return (T)cached;
            var component = pages[(int)p].GetComponentsInChildren<T>(true).FirstOrDefault(c => c.name == name);
            if (component) uiCache[key] = component;
            return component;
        }
        private TMP_Text Label(NodleihiPage p, string path)
        {
            var key = (p, path);
            if (labelCache.TryGetValue(key, out var cached) && cached) return cached;
            var node = pages[(int)p].transform.Find(path);
            var label = node ? node.GetComponent<TMP_Text>() : null;
            if (label) labelCache[key] = label;
            return label;
        }
        private void Set(NodleihiPage p, string path, string text)
        {
            var label = Label(p, path);
            if (label && label.text != text) label.text = text;
        }
        public void Notify(string text) { if (notification) notification.text = text; noticeUntil = Time.unscaledTime + 5; Debug.Log("[Nodleihi] " + text); }
        private void ToggleSound()
        {
            AudioListener.volume = AudioListener.volume > 0 ? 0 : 1;
            var image = pages[0].transform.Find("Sound/Icon");
            if (image) image.GetComponent<Image>().sprite = AudioListener.volume > 0 ? soundOnIcon : soundOffIcon;
            var titleVideo = pages[0].GetComponent<NodleihiTitleVideo>();
            if (titleVideo) titleVideo.RefreshMuteState();
        }

        private CancellationToken NewPageToken()
        {
            pageLifetime?.Cancel(); pageLifetime?.Dispose();
            pageLifetime = new CancellationTokenSource();
            return pageLifetime.Token;
        }
        private bool IsCurrent(int version) => this && version == pageVersion;

        public void Navigate(NodleihiPage target)
        {
            if (!characterMapNavigation) CancelCharacterMapTransition();
            // Preserve serialized page indices while making old login links safe.
            if (target == NodleihiPage.Login) target = NodleihiPage.Character;
            editingPlayer = -1;
            if (notification) notification.text = "";
            noticeUntil = 0;
            if (RaceRunning && target != NodleihiPage.Race && target != NodleihiPage.Result) AbortRace();
            CancelCountdown();
            CancelResultTransition();
            if (raceIntro) raceIntro.Release();
            pageVersion++; NewPageToken();
            CancelPageRequests();
            if (Current == NodleihiPage.Tutorial) StopTutorialVideo();
            if (Current == NodleihiPage.Camera) CloseRowingCheck(target == NodleihiPage.Race); // left mid-check: open cue → cancel, log aborted
            // Leaving match preparation without a race: rowing check logs go up with raceEventId null.
            if (target != NodleihiPage.Tutorial && target != NodleihiPage.Camera && target != NodleihiPage.Race && target != NodleihiPage.Result)
                CameraMotionSource.LinkTutorialLogs(null);
            if (Current == NodleihiPage.Result && target != Current) ClearPhotos();
            Current = target; PreviewPage(target);
            bool keepsStage = target == NodleihiPage.Camera || target == NodleihiPage.Race || target == NodleihiPage.Result;
            if (!keepsStage && river && (river.IsLoaded || river.IsLoading)) ReleaseStage();
            switch (target)
            {
                case NodleihiPage.Character: EnterCharacters(); break;
                case NodleihiPage.Map: RefreshMap(); break;
                case NodleihiPage.Tutorial: EnterTutorial(); break;
                case NodleihiPage.Camera: EnterCamera(); break;
                case NodleihiPage.Race: EnterRace(); break;
                case NodleihiPage.Result: ShowResult(); break;
                case NodleihiPage.Ranking: EnterRanking(); break;
            }
            RefreshCameraFeeds(); UpdateInputMode();
        }

        // ---------------------------------------------------------------- characters
        private bool Available(int c)
        {
            if (c < 0 || c >= characters.Length || !characters[c]) return false;
            if (IsOffline) return true;
            var server = Service.FindCharacter(characters[c].assetKey);
            return server != null && server.unlocked;
        }
        private string LockReason(int c)
        {
            if (IsOffline || c < 0 || c >= characters.Length || !characters[c]) return "";
            if (!characters[c].IsRegisteredOnServer) return "미등록";
            var server = Service.FindCharacter(characters[c].assetKey);
            return server == null ? "미등록" : server.unlocked ? "" : "잠김";
        }
        private void EnterCharacters()
        {
            contentLoaded = IsOffline; contentError = null;
            if (!IsOffline) LoadContent();
            RefreshCharacters();
        }
        private async void LoadContent()
        {
            if (contentLoading || IsOffline) return;
            int version = pageVersion; var token = pageLifetime.Token;
            contentLoading = true; contentLoaded = false; contentError = null; RefreshCharacters();
            try
            {
                await Service.LoadContentAsync(token);
                if (!IsCurrent(version)) return;
                contentLoaded = true;
                for (int p = 0; p < 4; p++)
                {
                    int pick = Session.picks[p];
                    if (pick >= 0 && !Available(pick)) { Session.picks[p] = -1; Match.characterIds[p] = null; }
                    else if (pick >= 0) Match.characterIds[p] = CharacterIdOf(pick);
                }
                Session.turn = Array.FindIndex(Session.picks, v => v < 0);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (IsCurrent(version)) contentError = MatchService.Describe(e); }
            finally { if (this) { contentLoading = false; if (IsCurrent(version)) RefreshCharacters(); } }
        }
        private string CharacterIdOf(int c)
        {
            if (c < 0 || c >= characters.Length || !characters[c]) return null;
            return IsOffline ? characters[c].characterId : Service.FindCharacter(characters[c].assetKey)?.characterId;
        }
        private void CommitPicks() { for (int p = 0; p < 4; p++) Match.characterIds[p] = Session.picks[p] >= 0 ? CharacterIdOf(Session.picks[p]) : null; }
        public void SelectCharacter(int character)
        {
            if (characterMapTransition || !contentLoaded || !Available(character)) return;
            int owner = Session.Owner(character);
            if (owner >= 0)
            {
                // The same thumbnail toggles its assigned player back to an empty seat.
                Session.Repick(owner);
                editingPlayer = owner;
            }
            else
            {
                int player = editingPlayer >= 0 ? editingPlayer : Session.turn;
                if (!Session.Replace(player, character)) return;
                GameAudio.Play("CharacterSelect");
                editingPlayer = -1;
            }
            CommitPicks(); RefreshCharacters();
        }
        public int CharacterPreviewForPlayer(int player) => Session.picks[player];
        public void EditCharacter(int player)
        {
            if (characterMapTransition) return;
            if (player < 0 || player >= 4 || !contentLoaded) return;
            editingPlayer = player;
            RefreshCharacters();
        }
        public void RandomizeCharacters()
        {
            if (characterMapTransition) return;
            if (!contentLoaded) return;
            if (!Session.Randomize(Available)) { Notify("선택할 수 있는 캐릭터가 네 명보다 적어요."); return; }
            GameAudio.Play("CharacterSelect");
            editingPlayer = -1; CommitPicks(); RefreshCharacters();
            foreach (var model in pages[(int)NodleihiPage.Character].GetComponentsInChildren<NodleihiCharacterPreview>())
                model.ReplayReveal();
        }
        private void RefreshCharacters()
        {
            var presentation = pages[(int)NodleihiPage.Character].GetComponent<CharacterSelectionPresentation>();
            string turnText = !contentLoaded ? (contentError ?? "캐릭터·맵·업적을 불러오는 중…") : editingPlayer >= 0 ? (editingPlayer + 1) + "P 변경" : Session.turn < 0 ? "완료!" : (Session.turn + 1) + "P 차례";
            Set(NodleihiPage.Character, "Turn", turnText);
            var badge = Find<Noddsay.StartScreen.RoundedPanel>(NodleihiPage.Character, "TurnBadge");
            badge.color = badge.bottomColor = Session.turn < 0 && editingPlayer < 0 && contentLoaded ? NodleihiUi.Green : NodleihiUi.Hex("096DAD"); badge.SetVerticesDirty();
            for (int c = 0; c < 8; c++)
            {
                var b = Find<Button>(NodleihiPage.Character, "Card" + c); int owner = Session.Owner(c);
                bool available = contentLoaded && Available(c);
                b.interactable = available && (owner >= 0 || editingPlayer >= 0 || Session.turn >= 0);
                var text = b.transform.Find("Owner").GetComponent<TMP_Text>();
                text.text = owner >= 0 ? (owner + 1) + "P 선택함" : contentLoaded && !available ? LockReason(c) : "";
                var feedback = b.GetComponent<MapSelection.MapButtonFeedback>();
                bool previewing = editingPlayer >= 0 && owner == editingPlayer;
                text.color = feedback ? NodleihiUi.Navy : NodleihiUi.Hex("B32626");
                var ownerBacking = b.transform.Find("Owner backing");
                if (ownerBacking) ownerBacking.gameObject.SetActive(!presentation && owner >= 0);
                if (feedback) feedback.SetSelected(previewing);
                else b.transform.Find("Face").GetComponent<Graphic>().color = previewing ? NodleihiUi.Cyan : NodleihiUi.Cream;
            }
            for (int p = 0; p < 4; p++)
            {
                var slot = Find<Button>(NodleihiPage.Character, "Slot" + p);
                int c = CharacterPreviewForPlayer(p);
                var model = slot.GetComponentInChildren<NodleihiCharacterPreview>(true);
                model.Show(c >= 0 && c < characters.Length ? characters[c] : null);
                slot.transform.Find("State").GetComponent<TMP_Text>().text = p == editingPlayer ? "다른 캐릭터를 골라 주세요" : Session.picks[p] >= 0 ? "클릭해서 변경" : "썸네일에서 골라 주세요";
                var feedback = slot.GetComponent<MapSelection.MapButtonFeedback>();
                if (feedback) feedback.SetSelected(p == editingPlayer || editingPlayer < 0 && p == Session.turn);
                else
                {
                    var slotFace = slot.transform.Find("Face").GetComponent<Noddsay.StartScreen.RoundedPanel>();
                    slotFace.color = slotFace.bottomColor = p == editingPlayer ? NodleihiUi.Cyan : NodleihiUi.Cream; slotFace.SetVerticesDirty();
                }
            }
            var map = Find<Button>(NodleihiPage.Character, "Map");
            map.interactable = contentLoaded ? Session.Count == 4 : !contentLoading;
            Set(NodleihiPage.Character, "Map/Label", !contentLoaded ? (contentLoading ? "불러오는 중…" : "다시 불러오기") : "맵 선택하기");
            var hint = TryFind<RectTransform>(NodleihiPage.Character, "PreviewHint"); if (hint) hint.gameObject.SetActive(false);
            if (presentation) presentation.Refresh(this, editingPlayer);
        }

        // ---------------------------------------------------------------- map
        public StageDefinition SelectedStage => stages ? stages.At(selectedStage) : null;
        private void SelectStage(int index)
        {
            if (!stages || !stages.At(index)) { Notify("등록된 맵이 없어요."); return; }
            selectedStage = index; RefreshMap();
            Notify(SelectedStage.displayName + " 맵을 선택했어요.");
        }
        private void RefreshMap()
        {
            if (mapPresentation) { RefreshMapAvailability(); return; }
            var stage = SelectedStage;
            string registration = stage == null ? "맵 설정 없음" : IsOffline ? "" : Service.FindMap(stage.serverSceneKey) != null ? "서버 맵 연결됨" : stage.IsRegisteredOnServer ? "서버에 활성 맵이 없어요" : "서버 맵 미등록 (sceneKey 없음)";
            Set(NodleihiPage.Map, "Info/MapInfo", stage == null ? "선택할 수 있는 맵이 없어요" : $"선택한 맵  {stage.displayName}\n{stage.courseNote}{(string.IsNullOrEmpty(registration) ? "" : "  ·  " + registration)}");
            Set(NodleihiPage.Map, "River/Caption", stage == null ? "강" : stage.displayName + " · 선택됨");
            Find<Button>(NodleihiPage.Map, "Begin").interactable = stage != null;
        }
        private async void PrepareMatch()
        {
            var stage = SelectedStage;
            if (stage == null || Session.Count != 4) { Notify("캐릭터 4명과 맵을 먼저 골라 주세요."); return; }
            var begin = Find<Button>(NodleihiPage.Map, "Begin"); if (!begin.interactable) return;
            int version = pageVersion; var token = pageLifetime.Token;
            begin.interactable = false;
            if (mapPresentation) mapPresentation.SetPreparing(true);
            try
            {
                if (IsOffline)
                {
                    // Web-launched players use the local roster and race under the catalog ID recorded by gameplay logs.
                    Match.mapId = AppSession.IsSignedIn ? CatalogMapId(stage) ?? stage.sceneName : stage.sceneName;
                    Match.mapName = stage.displayName;
                }
                else
                {
                    var map = Service.FindMap(stage.serverSceneKey);
                    if (map == null) { Notify(stage.IsRegisteredOnServer ? "서버에 활성화된 " + stage.displayName + " 맵이 없어요." : "이 맵은 아직 서버에 등록되지 않았어요 (sceneKey 미설정)."); return; }
                    Match.mapId = map.mapId; Match.mapName = map.name;
                }
                CommitPicks();
                await Service.PrepareAsync(token);
                if (!IsCurrent(version)) return;
                Session.tutorialStep = 0;
                Navigate(NodleihiPage.Tutorial);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (IsCurrent(version)) Notify(MatchService.Describe(e)); }
            finally
            {
                if (IsCurrent(version) && begin)
                {
                    if (mapPresentation) { mapPresentation.SetPreparing(false); RefreshMapAvailability(); }
                    else begin.interactable = true;
                }
            }
        }

        // ---------------------------------------------------------------- shared
        private void Update()
        {
            if (GetComponent<NodleihiOpeningVideo>() is { IsPlaying: true }) return;
            TickCharacterMapTransition(Time.unscaledDeltaTime);
            if (notification && Time.unscaledTime > noticeUntil) notification.text = "";
            if (Current == NodleihiPage.Tutorial) UpdateTutorial();
            if (Current == NodleihiPage.Camera) UpdateCameraCheck();
            if (Current == NodleihiPage.Race) UpdateRace();

            UpdateLiveCameraViews();
            var kb = Keyboard.current; if (kb == null || characterMapTransition) return;
            var selected = UnityEngine.EventSystems.EventSystem.current ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (selected && selected.GetComponent<TMP_InputField>()) return;
            if (kb.escapeKey.wasPressedThisFrame && frontendSettings) frontendSettings.Toggle();
        }
        private void OnEnable()
        {
            if (Current == NodleihiPage.Tutorial && tutorialPresentation) EnterTutorial();
            if (Service != null && Current == NodleihiPage.Result) ShowTeamMemories();
            if (stageReady && Current == NodleihiPage.Camera)
            { autoStartAttempted = false; BeginCameraIntro(); }
        }
        private void OnDisable()
        {
            CloseRowingCheck(false);
            CancelCharacterMapTransition();
            ClearTeamMemories();
            CancelCountdown();
            CancelResultTransition();
            if (raceIntro) raceIntro.Release();
        }
        private void OnDestroy()
        {
            pageVersion++;
            pageLifetime?.Cancel(); pageLifetime?.Dispose(); pageLifetime = null;
            foreach (var action in unbind) action();
            ReleaseStage();
            if (videoTexture) { videoTexture.Release(); Destroy(videoTexture); }
            ClearPhotos();
        }
    }
}
