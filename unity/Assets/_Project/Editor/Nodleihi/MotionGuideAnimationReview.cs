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
    public static class MotionGuideAnimationReview
    {
        public const string Report = "Artifacts/MotionGuideAnimationReview/review.txt";
        private const string Key = "Noddsay.MotionGuideAnimationReview";
        private static NodleihiFlow flow;
        private static bool active, built;
        private static double started, due, clock;
        private static int passed, frame;
        private static readonly Queue<(double delay, Action action)> steps = new Queue<(double, Action)>();
        private static RaceStageRoot Stage => flow.Stage;
        private static VisionInputRouter Router => Stage.Router;
        static MotionGuideAnimationReview() { EditorApplication.playModeStateChanged += Changed; }

        [MenuItem("noddsay/Product/Review Animated Motion Guides")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "RUNNING\nEditor synthetic inputs/preview or controlled velocity; physical webcam and Windows build are separate.\n");
            passed = 0; CheckAssets();
            SessionState.SetString(Key + ".origin", UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            SessionState.SetInt(Key + ".passed", passed); SessionState.SetBool(Key, true);
            StagePlaytestLauncher.RunScene("Assets/_Project/Scenes/Stage01_River.unity");
        }
        private static readonly List<int> ids = new List<int>();
        private static FakeMotionSource Fake => Stage.KeyboardSource;
        private static MotionGuideTeamView View(int t) => flow.raceMotionGuide.teams[t];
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
                steps.Clear(); ids.Clear(); started=EditorApplication.timeSinceStartup;
                EditorApplication.update -= Tick; EditorApplication.update += Tick;
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                string origin=SessionState.GetString(Key+".origin","");SessionState.EraseString(Key+".origin");
                if (!string.IsNullOrEmpty(origin)) EditorApplication.delayCall += () => EditorSceneManager.OpenScene(origin);
            }
        }
        private static void Add(double delay, Action action) => steps.Enqueue((delay,action));
        private static void Capture(string name) { ScreenCapture.CaptureScreenshot(Path.GetFullPath("Artifacts/MotionGuideAnimationReview/"+name+".png"),2); }
        private static void CheckAssets()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/Nodleihi/NodleihiUIRoot.prefab").GetComponent<NodleihiFlow>();
            Check(root.raceMotionGuide, "shared animated guide assigned");
            var clips = root.raceMotionGuide.catalog.entries.SelectMany(e => e.animations ?? Array.Empty<MotionGuideAnimationClip>()).Distinct().ToArray();
            Check(clips.Length == 15, "all 15 approved animation views assigned to the 13 motion codes");
            foreach (var clip in clips)
            {
                bool valid = true;
                for (int f = 0; f < clip.frameCount; f++)
                {
                    valid &= clip.TryGetFrame(f, out var page, out var uv) && uv.xMin >= 0 && uv.yMin >= 0 && uv.xMax <= 1 && uv.yMax <= 1;
                }
                Check(valid && clip.frameCount == 72 && Mathf.Approximately(clip.Duration, 6), "atlas frames, bounds and timing " + clip.name);
            }
            var textures = clips.SelectMany(c => c.pages).Distinct().ToArray();
            Check(textures.All(t => !t.isReadable && t.mipmapCount == 1), "atlases keep no CPU-readable copy or mipmap overhead");
            File.AppendAllText(Report, "ATLAS_MEMORY_MIB " + textures.Sum(t => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t)) / 1048576f + "\n");
            foreach (var graphic in root.raceMotionGuide.GetComponentsInChildren<Graphic>(true)) Check(!graphic.raycastTarget, "guide passes pointer input " + graphic.name);
        }
        private static void Request(int team, MotionCode code, int slot = 0)
        {
            int id=Router.AllocateRequestId();Check(Router.Request(new MotionRequest{requestId=id,team=(Team)team,playerSlot=slot,motionCodes=new[]{code},windowMs=30000}),"request "+code);
            ids.Add(id);
        }
        private static void Cancel() { foreach(int id in ids)Router.Cancel(id);ids.Clear(); }
        private static MotionGuideSpritePlayer Player(int team)
        {
            var v=View(team);flow.raceMotionGuide.catalog.TryGet(v.Motion,out var entry);return entry.isPaired?v.pairAnimation:v.soloAnimations[0];
        }
        private static bool PlayerOrNullPlaying(int team) => View(team).pairAnimation.IsPlaying || View(team).soloAnimations.Any(p=>p.IsPlaying);
        private static void Build()
        {
            foreach(var boat in new[]{Stage.Boat(0),Stage.Boat(1)})boat.Body.constraints|=RigidbodyConstraints.FreezePosition;
            foreach(MotionCode code in Enum.GetValues(typeof(MotionCode)))
            {
                int team=(int)code%2;
                Add(.25,()=>{Cancel();flow.raceMotionGuide.catalog.TryGet(code,out var entry);if(entry.isPaired)Request(team,code);else{Request(team,code,team*2+1);Request(team,code,team*2+2);}});
                Add(.35,()=>{
                    Check(View(team).HasPrompt && View(team).Motion==code && !View(1-team).HasPrompt,"request stays on its own team "+code);
                    var p=Player(team);Check(p && p.IsPlaying && p.image.texture && !p.image.raycastTarget,"transparent sprite is playing "+code);
                    frame=p.CurrentFrame;clock=p.StartedAt;
                });
                Add(.25,()=>{var p=Player(team);Check(p.CurrentFrame!=frame&&p.StartedAt==clock,"presenter updates advance rather than restart "+code);Fake.SimulateGesture(team*2+1);});
                Add(.15,()=>{flow.raceMotionGuide.catalog.TryGet(code,out var entry);Check(entry.isPaired?View(team).HasPrompt:View(team).CompletedMask==1,"one player cannot prematurely hide the partner prompt "+code);Fake.SimulateGesture(team*2+2);});
                Add(.25,()=>{Check(!View(team).HasPrompt&&!PlayerOrNullPlaying(team),"completion releases animation "+code);Cancel();});
            }
            Add(.2,()=>{Request(0,MotionCode.Patmat);Request(1,MotionCode.Fusion);});
            Add(.8,()=>{Capture("gameplay-patmat-fusion");clock=Player(0).StartedAt;Cancel();Request(0,MotionCode.Patmat);});
            Add(.2,()=>{Check(Player(0).StartedAt>clock,"fresh same-motion request restarts its demonstration");Cancel();Request(0,MotionCode.CrocClap);Request(1,MotionCode.Bow);});
            Add(6.2,()=>{Check(Player(0).CurrentClip.viewLabel=="짝!"&&Player(1).CurrentClip.viewLabel=="옆모습","all extra views play: crocodile close and bow side");Capture("gameplay-extra-motion-views");Cancel();});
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
            Debug.Log("[MotionGuideAnimationReview] "+(error??"SUCCESS "+passed));EditorApplication.isPlaying=false;
        }
    }

}
