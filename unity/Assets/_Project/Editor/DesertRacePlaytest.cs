using System.Collections;
using System.IO;
using System.Reflection;
using Noddsay.Desert;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.Nodleihi.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class DesertRacePlaytest
    {
        private const string Report = "output/desert/race/checks.txt";
        private static int failures;
        private static void Check(bool condition, string label)
        {
            File.AppendAllText(Report, (condition ? "PASS " : "FAIL ") + label + "\n");
            if (!condition) { failures++; Debug.LogError("Desert race check: " + label); }
        }
        public static void Run()
        {
            var stage = Object.FindAnyObjectByType<RaceStageRoot>();
            if (!Application.isPlaying || stage == null || stage.Boat(0).CourseMotor == null)
                throw new System.InvalidOperationException("Run the desert product race first.");
            Directory.CreateDirectory("output/desert/race"); failures = 0; File.WriteAllText(Report, "Desert product race checks\n");
            stage.StartCoroutine(Checks(stage));
        }
        private static void Pair(ManualMotionSource input, int first)
        { input.Stroke(first); input.Stroke(first + 1); }
        private static void Place(DesertCarpetController motor, float travel)
        {
            typeof(DesertCarpetController).GetField("loopTravel", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(motor, travel);
            motor.Recover(0);
        }
        // Skin of each seated figure in its carpet's space (deck top .45-.46, slab underside .31): nothing sinks more than 3 cm
        // into the deck or shows under it, and the hips rest on the deck instead of floating above it.
        private static void CheckCarpetSeats(RaceStageRoot stage, string when)
        {
            var baked = new Mesh(); var vertices = new System.Collections.Generic.List<Vector3>();
            for (int team = 0; team < 2; team++)
                foreach (var rider in stage.Boat(team).GetComponentsInChildren<RaftRider>())
                {
                    var figure = rider.GetComponentInChildren<Animator>();
                    var hips = figure ? figure.GetBoneTransform(HumanBodyBones.Hips) : null;
                    if (hips == null) { Check(false, when + ": rider without a humanoid figure"); continue; }
                    var deck = stage.Boat(team).transform;
                    Vector3 seat = deck.InverseTransformPoint(hips.position);
                    float lowest = float.PositiveInfinity, seated = float.PositiveInfinity; int underSlab = 0;
                    foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        if (!skin.enabled) continue;
                        skin.BakeMesh(baked, true); baked.GetVertices(vertices);
                        Matrix4x4 toDeck = deck.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                        foreach (var v in vertices)
                        {
                            Vector3 p = toDeck.MultiplyPoint3x4(v);
                            if (Mathf.Abs(p.x) > 1.3f || Mathf.Abs(p.z) > 1.6f) continue;
                            lowest = Mathf.Min(lowest, p.y); if (p.y < .31f) underSlab++;
                            if (Mathf.Abs(p.x - seat.x) <= .25f && Mathf.Abs(p.z - seat.z) <= .25f) seated = Mathf.Min(seated, p.y);
                        }
                    }
                    Check(lowest >= .42f && underSlab == 0 && seated <= .46f,
                        $"{when}: {figure.name} sits on the carpet deck (lowest={lowest:F3} seat={seated:F3} under slab={underSlab})");
                }
            Object.Destroy(baked);
        }
        private static IEnumerator Checks(RaceStageRoot stage)
        {
            var a = stage.Boat(0); var b = stage.Boat(1); var race = stage.Race;
            var input = stage.KeyboardSource.Input;
            var ca = a.GetComponent<DesertCarpetController>(); var cb = b.GetComponent<DesertCarpetController>();
            Check(stage.IsComplete && stage.View.View == RaceViewMode.Split, "complete shared stage and split view");
            Check(stage.Camera(0).rect == new Rect(0,0,.5f,1) && stage.Camera(1).rect == new Rect(.5f,0,.5f,1), "independent half-screen cameras");
            Check(Object.FindObjectsByType<VisionInputRouter>().Length == 1 && Object.FindObjectsByType<VisionCameraFeed>().Length == 1, "single input router / camera feed owner");
            for (int i = 0; i < 6; i++) yield return null; // Figures seated just now settle on the carpet one per frame.
            CheckCarpetSeats(stage, "selected crew");
            race.Hold(); var pa = a.Body.position; var pb = b.Body.position;
            Pair(input,1); Pair(input,3); yield return new WaitForSeconds(.4f);
            Check(Vector3.Distance(pa,a.Body.position)<.001f && Vector3.Distance(pb,b.Body.position)<.001f && race.Elapsed==0, "preparation holds both motors and clock");
            Check(race.Begin(), "common race start");
            yield return new WaitForSeconds(.1f);
            pa=a.Body.position; pb=b.Body.position; Pair(input,1);
            yield return new WaitForSeconds(.55f);
            Check(a.LeftStrokes==1 && a.RightStrokes==1 && Vector3.Distance(pa,a.Body.position)>.25f, "team 1 motion route drives carpet");
            // Planar only: the carpet bobs up and down by up to 6 cm while it floats, which is not driving.
            Check(b.LeftStrokes==0 && b.RightStrokes==0 && Vector3.ProjectOnPlane(b.Body.position-pb,Vector3.up).magnitude<.01f, "team 1 input does not drive team 2");
            Check(a.Progress>b.Progress && race.Elapsed>.5f && race.HasAppliedStroke, "real progress / ranking / common clock");
            Pair(input,3); yield return new WaitForSeconds(.5f);
            Check(b.LeftStrokes==1 && b.Speed>.1f, "team 2 motion route drives carpet");
            var settings=Object.FindAnyObjectByType<FrontendSettingsView>();
            settings.launcher.onClick.Invoke(); yield return null;
            Check(settings.modal.activeSelf && settings.cameraName != null, "settings launcher opens device and sound settings");
            ScreenCapture.CaptureScreenshot("output/desert/race/settings.png"); yield return new WaitForEndOfFrame(); settings.close.onClick.Invoke();
            Check(!settings.modal.activeSelf,"settings close button");
            bool sosA=race.RequestEscape(0), sosB=race.RequestEscape(1);
            Check(sosA && sosB && a.IsEscapeHeld && b.IsEscapeHeld && a.EscapeCooldownRemaining>0, "both SOS recoveries and cooldowns");
            Check(Vector3.Distance(a.Body.position,b.Body.position)>4.6f,"SOS does not stack the two carpets");
            Check(!a.TryStroke(KeyboardRowingBoat.OarSide.Left) && !race.RequestEscape(0),"SOS hold and cooldown reject repeated actions");
            race.Hold(); race.Begin(); yield return new WaitForSeconds(.1f);
            // Escape X needs no request (S15P31A206-220): both rowers within two seconds, at any time.
            input.DetectGesture(1,MotionCode.EscapeX);
            Check(!a.IsEscapeHeld && a.EmergencyEscapes==0,"one rower's X alone does not escape");
            input.DetectGesture(2,MotionCode.EscapeX);
            Check(a.IsEscapeHeld && a.EmergencyEscapes==1 && !b.IsEscapeHeld,"both rowers' X escapes without a request");
            race.Hold(); race.Begin(); yield return new WaitForSeconds(.1f);
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube); obstacle.name="Temporary collision verification";
            obstacle.transform.position=a.Body.position+a.transform.forward*3.4f+Vector3.up*1.2f;
            obstacle.transform.rotation=a.transform.rotation; obstacle.transform.localScale=new Vector3(5,4,1);
            Physics.SyncTransforms();
            // S15P31A206-255: an obstacle bounces the carpet back like the river raft; no daze and no blocked strokes.
            bool dazed=false, rowedAfterHit=false; int hitsBefore=a.WallHits; Vector3 start=a.Body.position, toward=a.transform.forward;
            float peak=float.MinValue, lastStroke=-1f;
            for(int i=0;i<25;i++)
            {
                if(i<9 && i%3==0) { Pair(input,1); lastStroke=Time.time; }
                yield return new WaitForSeconds(.1f);
                dazed |= a.IsDazed; peak=Mathf.Max(peak,Vector3.Dot(a.Body.position-start,toward));
                if(!rowedAfterHit && a.WallHits>hitsBefore && Time.time-lastStroke>.3f) rowedAfterHit=a.TryStroke(KeyboardRowingBoat.OarSide.Left);
            }
            float settled=Vector3.Dot(a.Body.position-start,toward);
            Check(a.WallHits>hitsBefore && a.LastWallHitTime>0 && settled<peak-.3f && !dazed && rowedAfterHit,
                $"physical obstacle bounces the carpet back without a stun (peak={peak:F2} now={settled:F2} dazed={dazed} rowed={rowedAfterHit})");
            Object.Destroy(obstacle); yield return null;
            // Lane edge: rowing into it at 50 degrees throws the carpet back onto the road instead of pinning it there.
            race.Hold(); race.Begin(); yield return new WaitForSeconds(.1f);
            Place(ca,30f); yield return new WaitForFixedUpdate();
            DesertLoopCourse.Project(a.Body.position,0,out float edgeAt,out Vector3 edgeCenter);
            Vector3 edgeRight=DesertLoopCourse.Right(edgeAt), edgeAlong=Vector3.ProjectOnPlane(DesertLoopCourse.Tangent(edgeAt),Vector3.up).normalized;
            Vector3 edgeStart=edgeCenter+edgeRight*(DesertLoopCourse.Width(edgeAt)-4.5f); edgeStart.y=a.Body.position.y;
            Vector3 edgeHeading=(edgeAlong*Mathf.Cos(50f*Mathf.Deg2Rad)+edgeRight*Mathf.Sin(50f*Mathf.Deg2Rad)).normalized;
            float edgeYaw=Mathf.Atan2(edgeHeading.x,edgeHeading.z)*Mathf.Rad2Deg;
            typeof(DesertCarpetController).GetField("yaw",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(ca,edgeYaw);
            a.Body.position=edgeStart; a.Body.rotation=Quaternion.Euler(0,edgeYaw,0); a.transform.SetPositionAndRotation(edgeStart,a.Body.rotation);
            yield return new WaitForFixedUpdate();
            int edgeHitsBefore=ca.BoundaryHits; bool edgeDazed=false; string edgeTrace="";
            float hitOffset=float.NaN, hitAlong=0f, bouncedTo=float.MaxValue, alongNow=0f; int samplesSinceHit=-1;
            for(int i=0;i<25;i++)
            {
                if(i<9 && i%3==0) Pair(input,1);
                yield return new WaitForSeconds(.1f);
                DesertLoopCourse.Project(a.Body.position,0,out float at,out Vector3 c);
                float off=Vector3.Dot(a.Body.position-c,DesertLoopCourse.Right(at));
                alongNow=Mathf.Repeat(at-edgeAt+DesertLoopCourse.Length*.5f,DesertLoopCourse.Length)-DesertLoopCourse.Length*.5f;
                if(samplesSinceHit<0 && ca.BoundaryHits>edgeHitsBefore) { samplesSinceHit=0; hitOffset=Mathf.Max(off,DesertLoopCourse.Width(at)-2.5f-.05f); hitAlong=alongNow; bouncedTo=off; }
                else if(samplesSinceHit>=0 && ++samplesSinceHit<=3) bouncedTo=Mathf.Min(bouncedTo,off);
                edgeTrace+=off.ToString("F2")+(ca.BoundaryHits>edgeHitsBefore?"*":"")+"/"+ca.Speed.ToString("F1")+"/"+Mathf.DeltaAngle(edgeYaw,a.transform.eulerAngles.y).ToString("F0")+" ";
                edgeDazed |= a.IsDazed;
            }
            float edgeTurn=Mathf.DeltaAngle(edgeYaw,a.transform.eulerAngles.y); // negative: the nose swung away from the right-hand edge
            Check(samplesSinceHit>=0 && hitOffset-bouncedTo>.1f && edgeTurn<-20f && alongNow-hitAlong>1f && !edgeDazed,
                $"lane edge bounces the carpet back, turns its nose away and it goes on along the road (hit at {hitOffset:F2}, bounced to {bouncedTo:F2}, turn {edgeTurn:F0} deg, along +{alongNow-hitAlong:F2} m, dazed={edgeDazed}, trace={edgeTrace})");
            race.Hold(); race.Begin(); yield return new WaitForSeconds(.1f);
            bool boosted=false;
            for(int i=0;i<12;i++) { Pair(input,1); yield return new WaitForSeconds(.25f); boosted |= a.IsComboBoostActive; }
            Check(boosted,"shared rowing combo starts carpet boost");
            float maxGrip=0;
            foreach(var rider in a.GetComponentsInChildren<RaftRider>()) maxGrip=Mathf.Max(maxGrip,rider.LeftHandGripError,rider.RightHandGripError);
            Check(maxGrip<.1f,"selected characters hold existing paddles (error="+maxGrip+")");
            race.Hold(); race.Begin();
            float approach=Mathf.Repeat(DesertLoopCourse.SphinxDistance-10-ca.startDistance,DesertLoopCourse.Length);
            Place(ca,approach); Place(cb,approach);
            yield return new WaitForSeconds(.2f);
            var qa=ca.GetComponent<SphinxQuizEncounter>(); var qb=cb.GetComponent<SphinxQuizEncounter>();
            Check(qa.State==SphinxQuizEncounter.QuizState.Answering && qb.State==SphinxQuizEncounter.QuizState.Answering,"both teams receive independent sphinx questions");
            Check(!a.CanEscape && !a.TryStroke(KeyboardRowingBoat.OarSide.Left),"quiz blocks SOS and rowing");
            ScreenCapture.CaptureScreenshot("output/desert/race/quiz.png"); yield return new WaitForEndOfFrame();
            int oldRequest=qa.RequestId;
            input.DetectGesture(1,MotionCode.CircleO); input.DetectGesture(2,MotionCode.EscapeX);
            yield return new WaitForSeconds(.1f);
            Check(qa.State==SphinxQuizEncounter.QuizState.Penalty && ca.IsQuizHeld && qa.RequestId==oldRequest && qb.State==SphinxQuizEncounter.QuizState.Answering,"different answers count as wrong for that team only");
            var correct=qb.CurrentQuestion.answer?MotionCode.CircleO:MotionCode.EscapeX;
            input.DetectGesture(3,correct); input.DetectGesture(4,correct);
            yield return new WaitForSeconds(.1f);
            Check(qb.State==SphinxQuizEncounter.QuizState.Correct,"same correct answer is accepted");
            yield return new WaitForSeconds(1.1f);
            Check(qb.State==SphinxQuizEncounter.QuizState.Cleared && !cb.IsQuizHeld && qa.State==SphinxQuizEncounter.QuizState.Penalty && ca.IsQuizHeld,"team 2 correct answer releases after one second without clearing team 1");
            yield return new WaitForSeconds(3.9f);
            Check(qa.State==SphinxQuizEncounter.QuizState.Cleared && !ca.IsQuizHeld,"penalty releases after five seconds");
            Check(a.EmergencyEscapes==0 && b.EmergencyEscapes==0,"sphinx quiz X answers never escape");
            race.Hold(); race.Begin(); yield return new WaitForSeconds(.1f);
            Check(qa.State==SphinxQuizEncounter.QuizState.Waiting && qb.State==SphinxQuizEncounter.QuizState.Waiting,"restart resets quiz state");
            Place(ca,approach); Place(cb,approach);
            yield return new WaitForSeconds(.2f);
            var incorrect=qb.CurrentQuestion.answer?MotionCode.EscapeX:MotionCode.CircleO;
            input.DetectGesture(3,incorrect); input.DetectGesture(4,incorrect);
            yield return new WaitForSeconds(.1f);
            Check(qb.State==SphinxQuizEncounter.QuizState.Penalty && cb.IsQuizHeld && qa.State==SphinxQuizEncounter.QuizState.Answering,"same wrong answer holds only its own team");
            input.DetectGesture(1,MotionCode.EscapeX);
            yield return new WaitForSeconds(.1f);
            Check(qa.State==SphinxQuizEncounter.QuizState.Answering && qa.FirstAnswer==false && !qa.SecondAnswer.HasValue,"one answer waits for the teammate");
            input.DetectGesture(1,MotionCode.CircleO);
            yield return new WaitForSeconds(.1f);
            Check(qa.State==SphinxQuizEncounter.QuizState.Answering && qa.FirstAnswer==false && !qa.SubmitMotion(qa.RequestId,1,"CIRCLE_O"),"a second answer from the same player is ignored");
            input.DetectGesture(2,MotionCode.CircleO);
            yield return new WaitForSeconds(.1f);
            Check(qa.State==SphinxQuizEncounter.QuizState.Penalty && ca.IsQuizHeld,"X/O disagreement is wrong too");
            Check(a.EmergencyEscapes==0 && b.EmergencyEscapes==0,"sphinx quiz X answers never escape (second round)");
            race.Hold(); race.Begin(); yield return new WaitForSeconds(.1f);
            Place(ca,DesertLoopCourse.Length-1); Place(cb,DesertLoopCourse.Length-1);
            Pair(input,1); Pair(input,3); yield return new WaitForSeconds(.8f);
            Check(a.HasFinished && b.HasFinished && race.FinishTime(0)>=0 && race.FinishTime(1)>=0,"real finish crossing produces common finish times");
            Check(race.State==RaceState.Finished,"both finishes end common race");
            // Character04 bends its legs down into the deck; seat it on the other team's other side and measure again.
            var flow = Object.FindAnyObjectByType<Noddsay.Nodleihi.NodleihiFlow>();
            var bent = flow != null ? System.Array.Find(flow.characters, c => c != null && c.name == "Character04") : null;
            Check(bent != null && stage.SeatCrew(0, 0, bent.rowerPrefab), "Character04 swaps onto team 1's left seat");
            for (int i = 0; i < 5; i++) yield return null;
            CheckCarpetSeats(stage, "after a character swap");
            File.AppendAllText(Report,"COMPLETE failures="+failures+"\n");
        }
    }
}
