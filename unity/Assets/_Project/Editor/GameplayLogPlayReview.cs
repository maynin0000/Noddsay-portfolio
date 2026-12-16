using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Noddsay.Core;
using Noddsay.Desert;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Networking;
using Noddsay.Networking.Dtos;
using Noddsay.Nodleihi;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Actual Unity Play mode, authored maps, fake input through the real router and HTTP to a LOCAL review DB.
    /// Item inventories and temporary collision blockers are deterministic test fixtures, not fabricated log payloads.
    /// Boats are never teleported to the finish. Camera recognition needs a separate human test.</summary>
    [InitializeOnLoad]
    public static class GameplayLogPlayReview
    {
        const string Key="Noddsay.GameplayLogPlayReview";
        static Task<User> login;
        static NodleihiFlow flow;
        static int state,stroke;
        static float nextStroke,nextItem,phaseAt;
        static double deadline;
        static string scene,output;
        static readonly List<GameObject> fixtures=new List<GameObject>();
        static bool fixturesRemoved;
        static string completedId;
        static float[] finishTimes;
        static Task flush;
        static bool resilience,sawRetry,dashboard,dashboardPaused;
        static float beforePause,nextReport;
        static GameplayLogPlayReview() { EditorApplication.playModeStateChanged+=Changed; }

        public static void RunBatch()
        {
            string url=Environment.GetEnvironmentVariable("NODDSAY_REVIEW_API");
            if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) || !uri.IsLoopback)throw new InvalidOperationException("Review requires an explicit loopback API URL.");
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity",OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Login()
        {
            if(!SessionState.GetBool(Key,false))return;
            AppSession.Configure(Environment.GetEnvironmentVariable("NODDSAY_REVIEW_API"));
            GameplayLogRecorder.AutomatedTest=true;
            login=AppSession.Auth.LoginAsync(new LoginRequest {email=Environment.GetEnvironmentVariable("NODDSAY_REVIEW_EMAIL"),password=Environment.GetEnvironmentVariable("NODDSAY_REVIEW_PASSWORD")});
        }
        static void Changed(PlayModeStateChange mode)
        {
            if(mode!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false))return;
            state=stroke=0;fixtures.Clear();fixturesRemoved=false;deadline=EditorApplication.timeSinceStartup+900;
            scene=Environment.GetEnvironmentVariable("NODDSAY_REVIEW_STAGE")??"Stage01_River";
            resilience=Environment.GetEnvironmentVariable("NODDSAY_REVIEW_MODE")=="RESILIENCE";
            dashboard=Environment.GetEnvironmentVariable("NODDSAY_REVIEW_MODE")=="DASHBOARD";dashboardPaused=false;
            sawRetry=false;nextReport=0;
            output=Path.GetFullPath((dashboard?"Artifacts/Dashboard248/":"Artifacts/Gameplay222/")+(resilience?"Resilience":scene));Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"status.txt"),"RUNNING\n");
            EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Play review timeout: state "+state);
                if(state==0) {
                    if(login==null || !login.IsCompleted)return;login.GetAwaiter().GetResult();
                    flow=Object.FindFirstObjectByType<NodleihiFlow>();if(!flow)return;
                    if(Environment.GetEnvironmentVariable("NODDSAY_REVIEW_TEAM_NAMES")=="1") {
                        flow.Match.SetTeamName(0,"한강 노젓기");flow.Match.SetTeamName(1,"사막 탐험대");
                    }
                    var stage=AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/_Project/Settings/Stages/"+scene+".asset");
                    flow.StartCoroutine(flow.EnterEditorPlaytest(stage));state=1;return;
                }
                if(state==1) {
                    if(flow.EditorPlaytestError!=null)throw new Exception(flow.EditorPlaytestError);
                    if(!flow.RaceRunning)return;
                    if(Environment.GetEnvironmentVariable("NODDSAY_REVIEW_TEAM_NAMES")=="1") {
                        Require((string)flow.Race.Telemetry.LastSnapshot["teams"][0]["teamName"]=="한강 노젓기","team one name captured at race start");
                        Require((string)flow.Race.Telemetry.LastSnapshot["teams"][1]["teamName"]=="사막 탐험대","team two name captured at race start");
                        // A later UI edit must not rewrite this race's name snapshot.
                        flow.Match.SetTeamName(0,"다음 경기 이름");
                    }
                    if(resilience) { beforePause=flow.Race.Elapsed;Time.timeScale=0;phaseAt=Time.realtimeSinceStartup;state=10;return; }
                    phaseAt=Time.time;nextStroke=Time.time+2;nextItem=Time.time+16;
                    if(dashboard) {
                        var router=flow.Stage.Router;var fake=flow.Stage.KeyboardSource;
                        for(int slot=1;slot<=4;slot++) {
                            fake.Input.Stroke(slot,StrokeDirection.Backward);
                            int request=router.AllocateRequestId();
                            router.Request(new MotionRequest{requestId=request,playerSlot=slot,team=slot<=2?Team.A:Team.B,motionCodes=new[]{MotionCode.Hula},windowMs=1200});
                            if(slot==1 || slot==4)fake.Input.DetectGesture(slot,MotionCode.Hula);
                            if(slot==3)router.Cancel(request);
                        }
                    }
                    // Deterministic item fixtures; consumption/effects/defence still use production methods.
                    for(int team=0;team<2;team++) {
                        var field=typeof(ItemInventory).GetField("heldItems",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                        var list=(List<RaceItemType>)field.GetValue(flow.Stage.Inventory(team));
                        list.Clear();list.AddRange(new[]{RaceItemType.Wings,RaceItemType.Siren,RaceItemType.LightningArrow});
                        var block=GameObject.CreatePrimitive(PrimitiveType.Cube);block.name=team==0?"Review rock fixture":"Review wall fixture";
                        var boat=flow.Stage.Boat(team);block.transform.position=boat.Body.position+boat.transform.forward*2;
                        block.transform.localScale=new Vector3(6,3,1);fixtures.Add(block);
                    }
                    state=2;return;
                }
                if(state==2) {
                    if(dashboard && !dashboardPaused && flow.Race.Elapsed>12) {dashboardPaused=true;Time.timeScale=0;beforePause=Time.realtimeSinceStartup;state=20;return;}
                    if(Time.realtimeSinceStartup>=nextReport) {
                        nextReport=Time.realtimeSinceStartup+10;
                        var progress=new JArray();
                        for(int t=0;t<2;t++) { var boat=flow.Stage.Boat(t);var carpet=boat.GetComponent<DesertCarpetController>();
                                progress.Add(new JObject { ["team"]=t+1,["position"]=boat.transform.position.ToString(),["speed"]=boat.Speed,["distance"]=carpet?carpet.CourseDistance:TropicalRiverCourse.Project(boat.Body.position).Distance,["progress"]=boat.Progress,["nextGate"]=boat.NextCheckpointDistance,["finished"]=boat.HasFinished }); }
                        File.WriteAllText(Path.Combine(output,"progress.json"),progress.ToString());
                        Capture(flow.Stage.Camera(0),Path.Combine(output,"progress.png"));
                    }
                    if(!fixturesRemoved && Time.time-phaseAt>3) { foreach(var fixture in fixtures)Object.Destroy(fixture);fixturesRemoved=true; }
                    if(flow.Race.State==RaceState.Finished) {
                        completedId=flow.Race.Telemetry.EventId;finishTimes=flow.Race.FinishTimesCopy();
                        Require(finishTimes.Any(t=>t>=0),"at least one boat crossed the authored finish");
                        var snapshot=flow.Race.Telemetry.LastSnapshot;
                        CheckNames(snapshot,"한강 노젓기");
                        Require(snapshot["itemEvents"].Any(e=>(string)e["eventType"]=="USE"),"actual item use recorded");
                        Require(snapshot["collisionEvents"].Any(),"actual physics/course collision recorded");
                        File.WriteAllText(Path.Combine(output,completedId+".expected.json"),snapshot.ToString());
                        if(dashboard) {
                            var live=flow.Race.GetComponent<LiveGameplayRecorder>().LastSnapshot;
                            CheckNames(live,"한강 노젓기");
                            for(int t=0;t<2;t++) {var boat=flow.Stage.Boat(t);
                                Require((int)live["seats"][t*2]["forward"]+(int)live["seats"][t*2]["backward"]==boat.LeftStrokes,"left seat matches actual accepted boat strokes");
                                Require((int)live["seats"][t*2+1]["forward"]+(int)live["seats"][t*2+1]["backward"]==boat.RightStrokes,"right seat matches actual accepted boat strokes");}
                            Require(live["requests"].Any(r=>(long)r["timedOut"]>0),"real request timeout recorded");
                            Require(live["requests"].Any(r=>(long)r["recognized"]>0),"real request recognition recorded");
                            File.WriteAllText(Path.Combine(output,completedId+".live.expected.json"),live.ToString());
                        }
                        Capture(flow.Stage.Camera(Math.Max(0,flow.Race.Winner)),Path.Combine(output,"finish.png"));
                        flush=GameplayLogOutbox.FlushNowAsync();phaseAt=Time.realtimeSinceStartup;state=3;return;
                    }
                    Drive();return;
                }
                if(state==3) {
                    if(GameplayLogOutbox.LastUploadedEventId!=completedId || (dashboard && LiveGameplayOutbox.LastUploadedEventId!=completedId)) {
                        if(Time.realtimeSinceStartup-phaseAt>60)throw new Exception("HTTP upload not acknowledged: "+GameplayLogOutbox.LastResult);
                        return;
                    }
                    // A second real local round is deliberately aborted; it must keep DNF/null finish times.
                    flow.Race.Hold();Require(flow.Race.Begin(),"second race begins");phaseAt=Time.realtimeSinceStartup;state=4;return;
                }
                if(state==4 && Time.realtimeSinceStartup-phaseAt>2) {
                    flow.Race.Abort();var record=flow.Race.Telemetry;
                    CheckNames(record.LastSnapshot,"다음 경기 이름");
                    if(dashboard)CheckNames(flow.Race.GetComponent<LiveGameplayRecorder>().LastSnapshot,"다음 경기 이름");
                    File.WriteAllText(Path.Combine(output,record.EventId+".expected.json"),record.LastSnapshot.ToString());
                    if(dashboard)File.WriteAllText(Path.Combine(output,record.EventId+".live.expected.json"),flow.Race.GetComponent<LiveGameplayRecorder>().LastSnapshot.ToString());
                    completedId=record.EventId;phaseAt=Time.realtimeSinceStartup;state=5;return;
                }
                if(state==5) {
                    if(GameplayLogOutbox.LastUploadedEventId!=completedId || (dashboard && LiveGameplayOutbox.LastUploadedEventId!=completedId)) {
                        if(Time.realtimeSinceStartup-phaseAt>60)throw new Exception("Abort upload not acknowledged: "+GameplayLogOutbox.LastResult);
                        return;
                    }
                    Finish(null);
                }
                if(state==20 && Time.realtimeSinceStartup-beforePause>=5) {Time.timeScale=1;state=2;return;}
                if(state==10 && Time.realtimeSinceStartup-phaseAt>=2) {
                    Require(Mathf.Abs(flow.Race.Elapsed-beforePause)<.02f,"pause must freeze the race clock");
                    Time.timeScale=1;phaseAt=Time.realtimeSinceStartup;state=11;return;
                }
                if(state==11 && Time.realtimeSinceStartup-phaseAt>=2) {
                    flow.Race.Abort();var record=flow.Race.Telemetry;
                    Require((long)record.LastSnapshot["pausedDurationMs"]>=1900,"paused duration persisted");
                    completedId=record.EventId;File.WriteAllText(Path.Combine(output,completedId+".expected.json"),record.LastSnapshot.ToString());
                    phaseAt=Time.realtimeSinceStartup;state=12;return;
                }
                if(state==12) {
                    string pending=Path.Combine(GameplayLogOutbox.Root,AppSession.Auth.CurrentUser.userId,completedId+".json");
                    sawRetry|=File.Exists(pending) && (GameplayLogOutbox.LastResult??"").StartsWith("전송 대기");
                    if(GameplayLogOutbox.LastUploadedEventId==completedId) { Require(sawRetry,"lost response must preserve the disk queue before retry");Finish(null);return; }
                    if(Time.realtimeSinceStartup-phaseAt>75)throw new Exception("resilience upload timeout: "+GameplayLogOutbox.LastResult);
                }
            }
            catch(Exception e) { Finish(e.ToString()); }
        }
        static void Drive()
        {
            var stage=flow.Stage;var fake=stage.KeyboardSource;
            for(int team=0;team<2;team++) {
                var boat=stage.Boat(team);if(boat.HasFinished)continue;
                // Higher-speed tuning can carry an automatic driver outside a checkpoint gate.
                // Use the normal SOS recovery back to an earned checkpoint; never award progress.
                if(!boat.GetComponent<DesertCarpetController>() && TropicalRiverCourse.Project(boat.Body.position).Distance>boat.NextCheckpointDistance+14f && boat.CanEscape) {
                    flow.Race.RequestEscape(team);continue;
                }
                var quiz=boat.GetComponent<SphinxQuizEncounter>();
                if(quiz && quiz.State==SphinxQuizEncounter.QuizState.Answering) {
                    var code=quiz.CurrentQuestion.answer?MotionCode.CircleO:MotionCode.EscapeX;
                    fake.Input.DetectGesture(team*2+1,code);fake.Input.DetectGesture(team*2+2,code);continue;
                }
                if(stage.Crocodile && boat.IsCrocodileHeld) {
                    fake.Input.DetectGesture(team*2+1,MotionCode.CrocClap);fake.Input.DetectGesture(team*2+2,MotionCode.CrocClap);continue;
                }
                if(stage.Items.IsLightningStruck(team)) {
                    var code=stage.Items.LightningDefenceCode(team);fake.Input.DetectGesture(team*2+1,code);fake.Input.DetectGesture(team*2+2,code);continue;
                }
                if(stage.Passage && stage.Passage.IsPassing(team)) {
                    fake.Input.DetectGesture(team*2+1,MotionCode.Bow);fake.Input.DetectGesture(team*2+2,MotionCode.Bow);continue;
                }
                if(stage.Race.IsEscapePromptActive(team)) {
                    fake.Input.DetectGesture(team*2+1,MotionCode.EscapeX);fake.Input.DetectGesture(team*2+2,MotionCode.EscapeX);continue;
                }
                if(Time.time>=nextItem && stage.Items.CanUse(team))flow.UseItem(team);
                if(Time.time<nextStroke)continue;
                var carpet=boat.GetComponent<DesertCarpetController>();
                Vector3 target=carpet?DesertLoopCourse.At(carpet.CourseDistance+10f):TropicalRiverCourse.CenterAtDistance(TropicalRiverCourse.Project(boat.Body.position).Distance+12f);
                // Follow the wide pond's shore around the authored central fountain, using normal rowing only.
                if(carpet) {
                    float measure=DesertOasisSurface.PondMeasure(target);
                    float lane=14f*Mathf.Clamp01((1.5f-measure)/.8f);
                    string tuning=Path.Combine(output,"lane.txt");
                    if(File.Exists(tuning) && float.TryParse(File.ReadAllText(tuning),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var configured))lane=configured*Mathf.Clamp01((1.5f-measure)/.8f);
                    target+=DesertLoopCourse.Right(carpet.CourseDistance+10f)*lane;
                }
                Vector3 direction=Vector3.ProjectOnPlane(target-boat.Body.position,Vector3.up);
                float error=Vector3.SignedAngle(Vector3.ProjectOnPlane(boat.transform.forward,Vector3.up),direction,Vector3.up)-boat.Body.angularVelocity.y*Mathf.Rad2Deg*.7f;
                int side=Mathf.Abs(error)>3?(error>0?0:1):(stroke&1);
                fake.Input.Stroke(team*2+side+1,StrokeDirection.Forward);
            }
            if(Time.time>=nextStroke){nextStroke=Time.time+.26f;stroke++;}
            if(Time.time>=nextItem)nextItem=Time.time+8;
        }
        static void Capture(Camera camera,string path)
        {
            if(!camera)return;var old=camera.targetTexture;var active=RenderTexture.active;var rect=camera.rect;
            var target=new RenderTexture(960,540,24);var image=new Texture2D(960,540,TextureFormat.RGB24,false);
            try {camera.rect=new Rect(0,0,1,1);camera.targetTexture=target;camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,960,540),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());}
            finally {camera.rect=rect;camera.targetTexture=old;RenderTexture.active=active;Object.DestroyImmediate(target);Object.DestroyImmediate(image);}
        }
        static void Require(bool condition,string message) { if(!condition)throw new Exception(message); }
        static void CheckNames(JObject snapshot,string first)
        {
            if(Environment.GetEnvironmentVariable("NODDSAY_REVIEW_TEAM_NAMES")!="1")return;
            Require((string)snapshot["teams"][0]["teamName"]==first,"first team name remains the race-start snapshot");
            Require((string)snapshot["teams"][1]["teamName"]=="사막 탐험대","second team name remains the race-start snapshot");
        }
        static void Finish(string error)
        {
            EditorApplication.update-=Tick;SessionState.EraseBool(Key);
            Time.timeScale=1;
            File.WriteAllText(Path.Combine(output,"status.txt"),error==null?"PASS: actual Unity Play -> localhost HTTP -> PostgreSQL receipts\nInput: AUTOMATED_TEST; authored map, real movement and effects; fixture inventory/blockers.\n":"FAIL\n"+error);
            EditorApplication.Exit(error==null?0:1);
        }
    }
}
