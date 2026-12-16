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
    public static class RaceWrongWayReview
    {
        public const string Report = "Artifacts/RaceWrongWayReview/review.txt";
        private const string Key = "Noddsay.RaceWrongWayReview";
        private static NodleihiFlow flow;
        private static bool active, built;
        private static double started, due, clock;
        private static int passed, frame;
        private static readonly Queue<(double delay, Action action)> steps = new Queue<(double, Action)>();
        private static RaceStageRoot Stage => flow.Stage;
        private static VisionInputRouter Router => Stage.Router;
        static RaceWrongWayReview() { EditorApplication.playModeStateChanged += Changed; }

        [MenuItem("noddsay/Product/Review Wrong Way Signs")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "RUNNING\nEditor synthetic inputs/preview or controlled velocity; physical webcam and Windows build are separate.\n");
            passed = 0; CheckDirectionRules();
            SessionState.SetString(Key + ".origin", UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            SessionState.SetInt(Key + ".passed", passed); SessionState.SetBool(Key, true);
            StagePlaytestLauncher.RunScene("Assets/_Project/Scenes/Stage01_River.unity");
        }
        private static WrongWayReviewProbe directionProbe;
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
        private static void Capture(string name) { ScreenCapture.CaptureScreenshot(Path.GetFullPath("Artifacts/RaceWrongWayReview/"+name+".png"),2); }
        private static void CheckDirectionRules()
        {
            var style = AssetDatabase.LoadAssetAtPath<RaceWrongWaySettings>(RaceWrongWayInstaller.SettingsPath);
            var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab").GetComponent<NodleihiFlow>();
            Check(root.raceWrongWay && root.raceWrongWay.signs.All(s=>s&&s.GetComponent<CanvasRenderer>()&&s.GetComponent<WrongWaySignGraphic>()), "shared signs and rendering references assigned");
            var tracker = new WrongWayTracker(style); var other = new WrongWayTracker(style);
            tracker.Tick(true,true,-2,-1,style.activationSeconds*.4f); Check(!tracker.Active, "brief reverse movement does not warn");
            tracker.Tick(true,true,-2,-1,style.activationSeconds); Check(tracker.Active && !other.Active, "sustained reverse rowing warns for that team only");
            tracker.Tick(true,false,2,1,style.recoverySeconds+.01f); Check(!tracker.Active, "correct direction clears warning");
            tracker.Tick(true,false,-2,-1,2); Check(!tracker.Active, "passive collision recoil does not warn");
            tracker.Tick(true,true,0,0,2); Check(!tracker.Active, "stationary boat does not warn");
            tracker.Tick(false,true,-2,-1,2); Check(!tracker.Active, "preparation and finished races do not warn");
            tracker.Tick(true,true,-2,-1,0); Check(!tracker.Active, "paused time does not accumulate a warning");
        }
        private static void Build()
        {
            foreach(var boat in new[]{Stage.Boat(0),Stage.Boat(1)})boat.Body.constraints|=RigidbodyConstraints.FreezePosition;
            Add(.3,()=>{Stage.Boat(0).Body.constraints &= ~RigidbodyConstraints.FreezePosition;directionProbe=new GameObject("Wrong way controlled velocity review").AddComponent<WrongWayReviewProbe>();directionProbe.stage=Stage;});
            Add(1.3,()=>{
                File.AppendAllText(Report,"DIRECTION " + directionProbe.Describe(flow.raceWrongWay.monitor) + "\n");
                Check(flow.raceWrongWay.monitor.IsWrongWay(0)&&!flow.raceWrongWay.monitor.IsWrongWay(1),"actual accepted reverse strokes and controlled velocity trigger only team A");
                Check(flow.raceWrongWay.groups[0].alpha>.8f,"floating sign becomes visible");
                Canvas.ForceUpdateCanvases();var sign=flow.raceWrongWay.signs[0];var corners=new Vector3[4];sign.GetWorldCorners(corners);
                File.AppendAllText(Report,"SIGN rect="+sign.rect+" anchored="+sign.anchoredPosition+" world="+string.Join(";",corners.Select(p=>p.ToString()))+" culled="+sign.GetComponent<CanvasRenderer>().cull+"\n");
                Capture("gameplay-wrong-way");
            });
            Add(.4,()=>directionProbe.reverse=false);
            Add(.65,()=>{Check(!flow.raceWrongWay.monitor.IsWrongWay(0),"forward strokes clear the monitored wrong-way state");Object.Destroy(directionProbe.gameObject);Stage.Boat(0).Body.constraints |= RigidbodyConstraints.FreezePosition;});
            Add(.25,()=>Finish(null));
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
            Debug.Log("[RaceWrongWayReview] "+(error??"SUCCESS "+passed));EditorApplication.isPlaying=false;
        }
    }
    [DefaultExecutionOrder(-1000)]
    public sealed class WrongWayReviewProbe : MonoBehaviour
    {
        public RaceStageRoot stage;public bool reverse=true;private float next;
        public string Describe(RaceWrongWayMonitor monitor)
        {
            var b=stage.Boat(0);var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var times=(float[])typeof(RaceWrongWayMonitor).GetField("lastStroke",flags).GetValue(monitor);
            var directions=(bool[])typeof(RaceWrongWayMonitor).GetField("reverseThrust",flags).GetValue(monitor);
            return "active="+monitor.isActiveAndEnabled+" racing="+stage.Race.IsRacing+" afloat="+b.IsAfloat+" stunned="+b.IsStunned+" backward="+b.LeftBackstrokes+" velocity="+b.Body.linearVelocity+" last="+times[0]+" reverse="+directions[0]+" now="+Time.time;
        }
        private void Update()
        {
            if(!stage)return;var boat=stage.Boat(0);var tangent=TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(boat.RouteDistance));
            boat.Body.rotation=Quaternion.LookRotation(tangent);boat.Body.linearVelocity=tangent*(reverse?-2:2);
            if(Time.time<next)return;next=Time.time+.3f;
            stage.KeyboardSource.Input.Stroke(1,reverse?StrokeDirection.Backward:StrokeDirection.Forward);
            stage.KeyboardSource.Input.Stroke(2,reverse?StrokeDirection.Backward:StrokeDirection.Forward);
        }
    }

}
