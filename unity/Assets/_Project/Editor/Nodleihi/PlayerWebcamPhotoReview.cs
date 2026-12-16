using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    [InitializeOnLoad]
    public static class PlayerWebcamPhotoReview
    {
        public const string Report = "Artifacts/PlayerWebcamPhotoReview/review.txt";
        private const string Key = "Noddsay.PlayerWebcamPhotoReview";
        private static NodleihiFlow flow;
        private static bool active, built;
        private static double started, due, clock;
        private static int passed, frame;
        private static readonly Queue<(double delay, Action action)> steps = new Queue<(double, Action)>();
        private static RaceStageRoot Stage => flow.Stage;
        private static VisionInputRouter Router => Stage.Router;
        static PlayerWebcamPhotoReview() { EditorApplication.playModeStateChanged += Changed; }

        [MenuItem("noddsay/Product/Review Player Webcam Photos")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "RUNNING\nEditor synthetic inputs/preview or controlled velocity; physical webcam and Windows build are separate.\n");
            passed = 0; CheckPhotoPixels();
            SessionState.SetString(Key + ".origin", UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            SessionState.SetInt(Key + ".passed", passed); SessionState.SetBool(Key, true);
            StagePlaytestLauncher.RunScene("Assets/_Project/Scenes/Stage01_River.unity");
        }
        private static WebcamPhotoReviewProbe photoProbe;
        private static List<Texture2D> savedPhotos;
        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            passed++; File.AppendAllText(Report, "PASS " + message + "\n");
        }
        private static void Changed(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
            {
                SessionState.EraseBool(Key); passed = SessionState.GetInt(Key+".passed",0); active=true; built=false; flow=null;
                steps.Clear(); started=EditorApplication.timeSinceStartup;
                EditorApplication.update -= Tick; EditorApplication.update += Tick;
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                string origin=SessionState.GetString(Key+".origin","");SessionState.EraseString(Key+".origin");
                if (!string.IsNullOrEmpty(origin)) EditorApplication.delayCall += () => EditorSceneManager.OpenScene(origin);
            }
        }
        private static void Add(double delay, Action action) => steps.Enqueue((delay,action));
        private static void Capture(string name) { ScreenCapture.CaptureScreenshot(Path.GetFullPath("Artifacts/PlayerWebcamPhotoReview/"+name+".png"),2); }
        internal static Texture2D DiagnosticPreview()
        {
            var image = new Texture2D(128, 64, TextureFormat.RGBA32, false);
            var colors = new[] { Color.red, Color.green, Color.blue, Color.yellow };
            var pixels = new Color[128 * 64];
            for (int y = 0; y < 64; y++) for (int x = 0; x < 128; x++) pixels[y * 128 + x] = y < 8 ? Color.black : y >= 56 ? Color.white : colors[x / 32];
            image.SetPixels(pixels); image.Apply(); return image;
        }
        private static bool Near(Color a, Color b) => Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b) < .12f;
        private static void CheckPhotoPixels()
        {
            var source = DiagnosticPreview(); Texture2D a = null, b = null;
            var previous = RenderTexture.active;
            try
            {
                a = PlayerPhotoCapture.Capture(source, new Rect(0,0,.5f,1), true, 960);
                b = PlayerPhotoCapture.Capture(source, new Rect(0,0,.5f,1), false, 960);
                Check(a.width == 64 && a.height == 64, "photo preserves team crop aspect and never upscales");
                Check(Near(a.GetPixel(16,32),Color.red) && Near(a.GetPixel(48,32),Color.green), "mirror-view team A contains its own two players only");
                Check(Near(b.GetPixel(16,32),Color.yellow) && Near(b.GetPixel(48,32),Color.blue), "raw webcam is mirrored into the same order as the HUD");
                Check(Near(a.GetPixel(16,60),Color.white) && Near(a.GetPixel(16,2),Color.black), "top/bottom orientation retained");
                Check(RenderTexture.active == previous, "photo readback restores render target");
                Check(PlayerPhotoCapture.Capture(null, new Rect(0,0,1,1),false,960) == null, "no preview produces no substitute character photo");
            }
            finally { Object.DestroyImmediate(source); if(a)Object.DestroyImmediate(a); if(b)Object.DestroyImmediate(b); }
        }
        private static void Progress(float a,float b)
        {
            var field=typeof(KeyboardRowingBoat).GetField("routeDistance",BindingFlags.Instance|BindingFlags.NonPublic);
            field.SetValue(Stage.Boat(0),a*TropicalRiverCourse.ApproximateLength);field.SetValue(Stage.Boat(1),b*TropicalRiverCourse.ApproximateLength);
            Invoke("UpdateRacePhotoCheckpoints");
        }
        private static void Invoke(string name)=>typeof(NodleihiFlow).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(flow,null);
        private static void Build()
        {
            foreach(var boat in new[]{Stage.Boat(0),Stage.Boat(1)})boat.Body.constraints|=RigidbodyConstraints.FreezePosition;
            Add(.3,()=>{Invoke("ClearPhotos");flow.CaptureRacePhoto("영상 없음 검사");});
            Add(1.3,()=>{Check(flow.PhotoCount==0,"missing webcam produces no game-camera fallback photo");photoProbe=new GameObject("Synthetic shared webcam review").AddComponent<WebcamPhotoReviewProbe>();Router.MotionSourceComponent=photoProbe;});
            Add(.3,()=>Progress(.27f,0));
            Add(.25,()=>{Check(flow.PhotoCount==1,"only first team crossing first checkpoint is photographed");Progress(.27f,.27f);});
            Add(.25,()=>{Check(flow.PhotoCount==2,"both teams have independent first-checkpoint photos");Progress(.27f,.27f);});
            Add(.2,()=>{Check(flow.PhotoCount==2,"remaining within checkpoint does not duplicate photos");Progress(.67f,.67f);});
            Add(.3,()=>{
                Check(flow.PhotoCount==4,"both teams capture two configured zones, four photos total");
                savedPhotos=((List<Texture2D>)typeof(NodleihiFlow).GetField("photos",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(flow)).ToList();
                Check(Near(savedPhotos[0].GetPixel(16,32),Color.red)&&Near(savedPhotos[1].GetPixel(16,32),Color.blue),"stored photos contain the corresponding player-preview pixels");
                File.WriteAllBytes("Artifacts/MotionGuideSprites/synthetic-team1-photo.png",savedPhotos[0].EncodeToPNG());
                photoProbe.PaintBlack();Check(!Near(savedPhotos[0].GetPixel(16,32),Color.black),"photos are independent stills, not mutable live webcam references");
                flow.Navigate(NodleihiPage.Result);
            });
            Add(.3,()=>{
                var image=flow.Find<RawImage>(NodleihiPage.Result,"Picture");
                Check(image.texture==savedPhotos[0]&&flow.Find<Button>(NodleihiPage.Result,"Download").interactable,"result and download use captured player photo");
                Check(Mathf.Abs(image.rectTransform.rect.width/image.rectTransform.rect.height-image.texture.width/(float)image.texture.height)<.01f,"result preview preserves webcam photo aspect");
                Capture("result-webcam-preview-synthetic");
            });
            Add(.25,()=>flow.Navigate(NodleihiPage.Character));
            Add(.3,()=>{Check(flow.PhotoCount==0&&savedPhotos.All(p=>!p),"leaving result releases all temporary webcam photos");Finish(null);});
            due=EditorApplication.timeSinceStartup+steps.Peek().delay;
        }
        private static void Tick()
        {
            if(!active||EditorApplication.isCompiling)return;
            try
            {
                if(EditorApplication.timeSinceStartup-started>160)throw new TimeoutException("Media review timed out.");
                if(!flow)flow=Object.FindAnyObjectByType<NodleihiFlow>();
                if(!built){if(!flow||!flow.StageReady||!flow.RaceRunning||flow.Current!=NodleihiPage.Race)return;built=true;Build();}
                if(steps.Count==0||EditorApplication.timeSinceStartup<due)return;
                steps.Dequeue().action();if(steps.Count>0)due=EditorApplication.timeSinceStartup+steps.Peek().delay;
            }
            catch(Exception e){Finish(e.ToString());}
        }
        private static void Finish(string error)
        {
            if(!active)return;active=false;EditorApplication.update-=Tick;
            File.AppendAllText(Report,error==null?"SUCCESS "+passed+" checks\n":"FAIL "+error+"\n");
            Debug.Log("[PlayerWebcamPhotoReview] "+(error??"SUCCESS "+passed));EditorApplication.isPlaying=false;
        }
    }
    public sealed class WebcamPhotoReviewProbe : MonoBehaviour, IMotionSource, IMotionPreviewSource
    {
        private ManualMotionSource input;private Texture2D preview;
        private ManualMotionSource Input=>input??(input=new ManualMotionSource(()=>(long)(Time.realtimeSinceStartupAsDouble*1000)));
        public event Action<StrokeEvent> StrokeDetected{add=>Input.StrokeDetected+=value;remove=>Input.StrokeDetected-=value;}
        public event Action<RowStateEvent> RowStateChanged{add=>Input.RowStateChanged+=value;remove=>Input.RowStateChanged-=value;}
        public event Action<GestureEvent> GestureDetected{add=>Input.GestureDetected+=value;remove=>Input.GestureDetected-=value;}
        public event Action<TrackingEvent> TrackingChanged{add=>Input.TrackingChanged+=value;remove=>Input.TrackingChanged-=value;}
        public MotionStatus Status=>Input.Status;public TrackingState GetTracking(int slot)=>Input.GetTracking(slot);
        public void Request(MotionRequest request)=>Input.Request(request);public void Cancel(int id)=>Input.Cancel(id);public void SetRound(RoundState state)=>Input.SetRound(state);
        public Texture PreviewTexture=>preview;public bool PreviewMirrored=>true;
        public bool TryGetPlayerRegion(int slot,out Rect region){region=new Rect((slot-1)*.25f,0,.25f,1);return slot>=1&&slot<=4;}
        private void OnEnable(){for(int i=1;i<=4;i++)Input.SetTracking(i,TrackingState.Tracked);preview=PlayerWebcamPhotoReview.DiagnosticPreview();}
        public void PaintBlack(){preview.SetPixels(Enumerable.Repeat(Color.black,preview.width*preview.height).ToArray());preview.Apply();}
        private void OnDisable(){Input.SetRound(RoundState.End);if(preview)Destroy(preview);}
    }
}
