using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Noddsay.EnvironmentPresentation;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Nodleihi;
using Noddsay.Nodleihi.Editor;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Noddsay.Editor
{
    [InitializeOnLoad]
    public static class RaceCourseMarkerReview
    {
        public const string Report="Artifacts/CourseMarkers/review.txt";
        private const string Key="Noddsay.CourseMarkerReview";
        private static int passed,phase;
        private static NodleihiFlow flow;
        private static double started,due;
        static RaceCourseMarkerReview()
        {
            EditorApplication.playModeStateChanged+=change=>
            {
                if(change==PlayModeStateChange.EnteredPlayMode&&SessionState.GetBool(Key,false))
                {
                    SessionState.EraseBool(Key);flow=null;phase=0;started=EditorApplication.timeSinceStartup;due=0;
                    EditorApplication.update-=Tick;EditorApplication.update+=Tick;
                }
                if(change==PlayModeStateChange.ExitingPlayMode){EditorApplication.update-=Tick;Time.timeScale=1;}
            };
        }
        [MenuItem("noddsay/Product/Review Start and Finish Markers")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));File.WriteAllText(Report,"RUNNING: authored river scenery and keyboard Play.\n");passed=0;
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var stage=RaceStageRoot.FindIn(scene);Check(stage&&stage.IsComplete,"existing stage and its two teams retained");
            var markers=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<RaceCourseMarker>(true)).ToArray();
            Check(markers.Length==2,"exactly one start and one finish marker");
            foreach(var marker in markers)
            {
                string expected=marker.kind==RaceCourseMarker.MarkerKind.Start?"START":"FINISH";
                Check(marker.frontLabel.text==expected&&marker.backLabel.text==expected,"readable label on both approaches: "+expected);
                Check(marker.GetComponentsInChildren<Collider>(true).Length==0,"marker scenery cannot block boats or camera collision probes");
                Check(marker.waterLine&&marker.waterLine.enabled&&marker.waterLine.GetComponent<MeshFilter>().sharedMesh.subMeshCount==3,"checkerboard and gold edge ribbon present");
                Check(Vector3.Distance(marker.transform.position,TropicalRiverCourse.CenterAtDistance(marker.routeDistance))<.01f,"ribbon aligned to course water at its route distance");
                float t=TropicalRiverCourse.ParameterAtDistance(marker.routeDistance);
                Check(Vector3.Dot(marker.transform.forward,TropicalRiverCourse.Tangent(t))>.999f,"line crosses the direction of travel");
                Check(marker.waterLine.sharedMaterials.All(m=>m&&m.shader.isSupported),"line material dependencies available");
                Check(marker.frontLabel.font.atlasPopulationMode==TMPro.AtlasPopulationMode.Static,"dedicated static sign font does not modify UI font atlases");
                if(marker.kind==RaceCourseMarker.MarkerKind.Finish)
                {
                    Check(Mathf.Abs(marker.completionDistance-TropicalRiverCourse.Checkpoints[^1].Distance)<.001f&&marker.routeDistance<marker.completionDistance,"visual FINISH precedes the unchanged authoritative finish plane");
                    Check(marker.replacedVisuals.Length>0&&marker.replacedVisuals.All(r=>r&&!r.enabled),"old finish scenery replaced without removing checkpoint logic");
                }
                else for(int team=0;team<stage.TeamCount;team++)
                {
                    Check(Mathf.Abs(marker.signRouteDistance-marker.routeDistance)<.01f,"START sign and checkered ribbon share the same course plane");
                    Check(marker.sign.GetComponentsInChildren<TMPro.TMP_Text>().Count(text=>text.name=="Front lettering")==1,"only one shared START plaque is present");
                    float gap=marker.routeDistance-TropicalRiverCourse.Project(stage.Boat(team).transform.position).Distance;
                    Check(gap>0&&gap<=3,"START ribbon is within 3 metres of launch team "+team);
                }
            }
            Check(scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<CheckpointGate>(true)).Count()==TropicalRiverCourse.Checkpoints.Length,"all original checkpoint components retained");
            File.AppendAllText(Report,"PASS authored checks="+passed+"\n");
            SessionState.SetBool(Key,true);StagePlaytestLauncher.RunScene(scene.path);
        }
        private static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup-started>100)throw new TimeoutException("Marker Play review timed out.");
                if(!flow)flow=Object.FindAnyObjectByType<NodleihiFlow>();
                if(!flow||!flow.StageReady||(phase==0&&!flow.RaceRunning)||EditorApplication.timeSinceStartup<due)return;
                if(phase==0){Time.timeScale=0;due=EditorApplication.timeSinceStartup+.8;}
                if(phase==1||phase==3){ScreenCapture.CaptureScreenshot(Path.GetFullPath("Artifacts/CourseMarkers/"+(phase==1?"start-gameplay":"finish-gameplay")+".png"),2);due=EditorApplication.timeSinceStartup+.8;}
                if(phase==2)
                {
                    float distance=TropicalRiverCourse.Checkpoints[^1].Distance-9;
                    float t=TropicalRiverCourse.ParameterAtDistance(distance);
                    for(int team=0;team<flow.Stage.TeamCount;team++)
                    {
                        var boat=flow.Stage.Boat(team);
                        var position=TropicalRiverCourse.Center(t)+TropicalRiverCourse.Right(t)*(team==0?-4:4)+Vector3.up*.03f;
                        var rotation=Quaternion.LookRotation(TropicalRiverCourse.Tangent(t));
                        boat.enabled=false;
                        boat.Body.interpolation=RigidbodyInterpolation.None;
                        boat.Body.isKinematic=true;
                        boat.transform.SetPositionAndRotation(position,rotation);
                        boat.Body.position=position;boat.Body.rotation=rotation;
                        Physics.SyncTransforms();
                        Check(Mathf.Abs(TropicalRiverCourse.Project(boat.transform.position).Distance-distance)<1,"runtime finish approach positioned for team "+team);
                        flow.Stage.Follow(team).Snap();
                        flow.Stage.Follow(team).enabled=false;
                    }
                    due=EditorApplication.timeSinceStartup+.8;
                }
                if(phase==4)
                {
                    float finish=TropicalRiverCourse.Checkpoints[^1].Distance;
                    var type=typeof(KeyboardRowingBoat);
                    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    for(int team=0;team<flow.Stage.TeamCount;team++)
                    {
                        var boat=flow.Stage.Boat(team);boat.Body.isKinematic=false;
                        type.GetProperty("PassedCheckpoints").SetValue(boat,19);
                        type.GetField("startedAt",flags).SetValue(boat,Time.time-2);
                        type.GetField("routeDistance",flags).SetValue(boat,finish-5);
                        void Step(float before,float after)
                        {
                            var lane=TropicalRiverCourse.Right(TropicalRiverCourse.ParameterAtDistance(after))*(team==0?-4:4);
                            type.GetField("previousPhysicsPosition",flags).SetValue(boat,TropicalRiverCourse.CenterAtDistance(before)+lane);
                            boat.Body.position=TropicalRiverCourse.CenterAtDistance(after)+lane+Vector3.up*.03f;
                            boat.transform.position=boat.Body.position;
                            type.GetMethod("UpdateRouteProgress",flags).Invoke(boat,new object[]{true});
                        }
                        Step(finish-4,finish-3.3f);
                        Check(!boat.HasFinished,"crossing the visual ribbon alone does not end team "+team);
                        Step(finish-.2f,finish+.2f);
                        Check(boat.HasFinished,"team finishes beyond the ribbon at the authoritative plane "+team);
                        flow.Stage.Follow(team).Snap();
                    }
                    due=EditorApplication.timeSinceStartup+.6;
                }
                if(phase==5)
                {
                    Check(flow.Current==NodleihiPage.Race,"happy finish remains visible before the result transition");
                    for(int team=0;team<flow.Stage.TeamCount;team++)
                    {
                        var crew=flow.Stage.Boat(team).GetComponent<RaftCrew>();
                        Check(crew&&crew.Seat(0)&&crew.Seat(1),"both explicit rower seats available for team "+team);
                        for(int side=0;side<2;side++)Check(crew.Seat(side).IsFinishCheering,"finished rower releases the paddle and raises both arms: "+team+"/"+side);
                    }
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Artifacts/CourseMarkers/finish-cheer.png"),2);
                    due=EditorApplication.timeSinceStartup+2.5;
                }
                if(phase==6)
                {
                    Check(flow.Current==NodleihiPage.Result,"results open after the configured finish celebration");
                    File.AppendAllText(Report,"SUCCESS authored alignment/collision checks and split-screen START/FINISH Play captures.\n");
                    EditorApplication.update-=Tick;Time.timeScale=1;EditorApplication.isPlaying=false;
                }
                phase++;
            }
            catch(Exception error){File.AppendAllText(Report,"FAIL "+error+"\n");EditorApplication.update-=Tick;Time.timeScale=1;EditorApplication.isPlaying=false;Debug.LogException(error);}
        }
        private static void Check(bool valid,string message)
        {
            if(!valid)throw new InvalidOperationException(message);passed++;File.AppendAllText(Report,"PASS "+message+"\n");
        }
    }
}
