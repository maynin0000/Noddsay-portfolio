using System;
using System.IO;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    [InitializeOnLoad]
    public static class RaceHudLayoutReview
    {
        public const string Report = "Artifacts/HudLayoutReview/review.txt";
        private static int passed;
        private static readonly Vector3[] Corners = new Vector3[4];
        private const string PlayKey = "Noddsay.RaceHudLayoutReview";
        private static NodleihiFlow flow;
        private static RaceCameraUiSettings previewSettings;
        private static double started, due;
        private static int phase;
        static RaceHudLayoutReview()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PlayKey,false))
                {
                    SessionState.EraseBool(PlayKey); flow=null;phase=0;
                    started=EditorApplication.timeSinceStartup;due=0;
                    EditorApplication.update -= PlayTick; EditorApplication.update += PlayTick;
                }
                if (change == PlayModeStateChange.ExitingPlayMode) { EditorApplication.update -= PlayTick; Time.timeScale=1; }
            };
        }

        [MenuItem("noddsay/Product/Review Responsive Race HUD In Play")]
        public static void RunPlay()
        {
            SessionState.SetBool(PlayKey,true);
            StagePlaytestLauncher.RunScene("Assets/_Project/Scenes/Stage01_River.unity");
        }
        private static void PlayTick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup-started>100) throw new TimeoutException("HUD play review timed out.");
                if (!flow) flow=Object.FindAnyObjectByType<NodleihiFlow>();
                if (!flow || !flow.StageReady || !flow.RaceRunning || flow.Current != NodleihiPage.Race || EditorApplication.timeSinceStartup<due) return;
                if (phase == 0)
                {
                    Time.timeScale=0;
                    previewSettings=Object.Instantiate(flow.cameraUiSettings);
                    flow.cameraUiSettings=previewSettings;
                    Canvas.ForceUpdateCanvases();
                    foreach(var view in flow.GetComponentsInChildren<RaceTeamHudLayout>(true)) { view.RefreshLayout();AssertLayout(view); }
                    due=EditorApplication.timeSinceStartup+.8;
                }
                if (phase == 1 || phase == 3 || phase == 5)
                {
                    foreach(var view in flow.GetComponentsInChildren<RaceTeamHudLayout>(true)) { view.RefreshLayout();AssertLayout(view); }
                    string name=phase==1?"normal":phase==3?"large-camera":"narrow-camera";
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Artifacts/HudLayoutReview/"+name+".png"),2);
                    due=EditorApplication.timeSinceStartup+.8;
                }
                if (phase == 2 || phase == 4)
                {
                    previewSettings.dockedBounds=phase==2?new Vector2(360,340):new Vector2(180,320);
                    due=EditorApplication.timeSinceStartup+.8;
                }
                if (phase == 6)
                {
                    File.AppendAllText(Report,"SUCCESS runtime camera resizing: normal, large and narrow; both teams keep fixed gaps and outside-edge/bottom alignment\n");
                    EditorApplication.update-=PlayTick; Time.timeScale=1; EditorApplication.isPlaying=false;
                }
                phase++;
            }
            catch(Exception error)
            {
                File.AppendAllText(Report,"FAIL Play "+error+"\n"); EditorApplication.update-=PlayTick; Time.timeScale=1; EditorApplication.isPlaying=false;
                Debug.LogException(error);
            }
        }

        [MenuItem("noddsay/Product/Review Responsive Race HUD")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report)); File.WriteAllText(Report, "RUNNING: isolated shared HUD prefab; no physical webcam required.\n");
            passed = 0;
            var root = PrefabUtility.LoadPrefabContents(RaceActionHudInstaller.RootPath);
            try
            {
                var views = root.GetComponentsInChildren<RaceTeamHudLayout>(true);
                Check(views.Length == 2, "both teams have explicit layout bindings");
                var canvas = root.GetComponentInChildren<Canvas>(true);
                canvas.GetComponent<CanvasScaler>().enabled = false;
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.transform.localScale = Vector3.one;
                var sizes = new[] { new Vector2(230, 200), new Vector2(320, 240), new Vector2(400, 190),
                    new Vector2(230, 420), new Vector2(180, 500), new Vector2(525, 360) };
                foreach (Vector2 pageSize in new[] { new Vector2(1280,720), new Vector2(1280,960), new Vector2(1920,720) })
                foreach (Vector2 size in sizes)
                foreach (Vector3 cameraScale in new[] { Vector3.one, new Vector3(1.15f,.9f,1) })
                foreach (var view in views)
                {
                    view.page.sizeDelta = pageSize;
                    var card = view.cameraCard;
                    card.anchorMin = card.anchorMax = card.pivot = view.rightTeam ? Vector2.right : Vector2.zero;
                    card.sizeDelta = size; card.localScale = cameraScale;
                    card.anchoredPosition = new Vector2(view.rightTeam ? -20 : 20,20);
                    Rect before = Bounds(card, view.page);
                    view.RefreshLayout();
                    AssertLayout(view);
                    Rect after=Bounds(card,view.page);
                    Check(Near(before,after),"layout preserves the camera dimensions, aspect and position");
                    Vector2 position = view.combo.anchoredPosition;
                    Vector3 scale = view.combo.localScale;
                    view.RefreshLayout();
                    Check((view.combo.anchoredPosition-position).sqrMagnitude < .0001f && (view.combo.localScale-scale).sqrMagnitude < .0001f, "repeated layout does not drift");
                }
                foreach (var view in views)
                {
                    var combo = view.combo.GetComponent<RaceComboView>();
                    var sos = view.sos.GetComponent<RaceSosView>();
                    combo.Present(5, 10, false); sos.Present(12, 20, true);
                    string comboText = combo.valueLabel.text;
                    float recovery = sos.graphic.RecoveryProgress;
                    view.cameraCard.sizeDelta = new Vector2(270, 310); view.RefreshLayout();
                    Check(combo.valueLabel.text == comboText && Mathf.Approximately(sos.graphic.RecoveryProgress,recovery), "resizing leaves combo and SOS cooldown state intact");
                    Vector2 position = view.combo.anchoredPosition;
                    combo.Present(10, 10, true); view.RefreshLayout();
                    Check((view.combo.anchoredPosition-position).sqrMagnitude < .0001f, "MAX glow leaves icon alignment and spacing unchanged");
                    view.cameraCard.gameObject.SetActive(false); view.cameraCard.gameObject.SetActive(true);
                    Canvas.ForceUpdateCanvases(); AssertLayout(view);
                    Check(view.cameraCard.GetComponentInChildren<CameraPlayerDivider>(true), "player separator remains connected");
                    Check(view.cameraCard.GetComponentInChildren<RawImage>(true), "live feed remains connected");
                }
                File.AppendAllText(Report, "SUCCESS " + passed + " checks\n"); Debug.Log("[RaceHudLayoutReview] SUCCESS " + passed);
            }
            catch (Exception error) { File.AppendAllText(Report, "FAIL " + error + "\n"); throw; }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void AssertLayout(RaceTeamHudLayout view)
        {
            Rect card = Bounds(view.cameraCard,view.page);
            var ring = view.comboGraphic.GetComponent<RaceActionGraphic>();
            Rect combo = BodyBounds(ring.rectTransform,ring.LayoutBounds,view.page);
            var sosView = view.sos.GetComponent<RaceSosView>();
            Rect sos = BodyBounds(sosView.graphic.rectTransform,sosView.graphic.LayoutBounds,view.page);
            var icon = view.sos.Find("WarningIcon") as RectTransform;
            if (icon)
            {
                Rect accent = Bounds(icon,view.page);
                sos = Rect.MinMaxRect(Mathf.Min(sos.xMin,accent.xMin),Mathf.Min(sos.yMin,accent.yMin),
                    Mathf.Max(sos.xMax,accent.xMax),Mathf.Max(sos.yMax,accent.yMax));
            }
            Check(!combo.Overlaps(card) && !sos.Overlaps(card), "camera clears both icon bodies");
            Check(!combo.Overlaps(sos), "SOS and SYNC bodies do not overlap");
            Check(Mathf.Abs(combo.yMin-sos.yMin)<.03f, "SYNC and SOS share the same bottom baseline");
            Check(Mathf.Abs(combo.yMin-card.yMax-view.settings.cameraGap)<.03f,
                "camera-to-icon gap stays fixed while the camera resizes");
            float gap = view.rightTeam ? combo.xMin-sos.xMax : sos.xMin-combo.xMax;
            Check(Mathf.Abs(gap-view.settings.actionGap)<.03f, "SYNC-to-SOS gap stays fixed at every scale");
            Check(Mathf.Abs(view.rightTeam ? combo.xMax-card.xMax : combo.xMin-card.xMin)<.03f,
                "SYNC aligns exactly with its camera's outside edge");
            Check(combo.xMin>=card.xMin-.03f && combo.xMax<=card.xMax+.03f && sos.xMin>=card.xMin-.03f && sos.xMax<=card.xMax+.03f,
                "both icon bodies stay inside the camera's horizontal span");
            var viewport = view.page.rect;
            Check(combo.xMin>=viewport.xMin-.03f && combo.xMax<=viewport.xMax+.03f && sos.xMin>=viewport.xMin-.03f && sos.xMax<=viewport.xMax+.03f,
                "icons stay on screen");
            Check(view.rightTeam ? Mathf.Min(combo.xMin,sos.xMin)>=viewport.center.x : Mathf.Max(combo.xMax,sos.xMax)<=viewport.center.x,
                "icons stay within their own team's viewport");
            Check(Mathf.Max(combo.yMax,sos.yMax)<=Bounds(view.headerBottom,view.page).yMin+.03f,
                "icon bodies clear the header");
        }
        private static Rect BodyBounds(RectTransform graphic,Rect local,RectTransform page)
        {
            Vector2 min = page.InverseTransformPoint(graphic.TransformPoint(local.min)), max = min;
            foreach(var point in new[]{new Vector2(local.xMin,local.yMax),local.max,new Vector2(local.xMax,local.yMin)})
            {
                Vector2 position = page.InverseTransformPoint(graphic.TransformPoint(point));
                min=Vector2.Min(min,position);max=Vector2.Max(max,position);
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        private static bool Near(Rect a,Rect b) => (a.min-b.min).sqrMagnitude < .0001f && (a.size-b.size).sqrMagnitude < .0001f;
        private static Rect Bounds(RectTransform target,RectTransform page)
        {
            target.GetWorldCorners(Corners); Vector2 min = page.InverseTransformPoint(Corners[0]), max = min;
            for (int i=1;i<Corners.Length;i++) { Vector2 p=page.InverseTransformPoint(Corners[i]); min=Vector2.Min(min,p);max=Vector2.Max(max,p); }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        private static void Check(bool valid,string description)
        {
            if (!valid) throw new InvalidOperationException(description);
            passed++; File.AppendAllText(Report,"PASS "+description+"\n");
        }
    }
}
