using System;
using System.IO;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Real trigger/physics regression checks. Live review changes are confined to Play mode.</summary>
    [InitializeOnLoad]
    public static class RiverBoostPlaytest
    {
        private const string Running = "Noddsay.RiverBoost.BatchValidation";
        private const string Batch = "Noddsay.RiverBoost.ExitEditor";
        private const string Background = "Noddsay.RiverBoost.OriginalBackground";
        private static KeyboardRowingBoat boat;
        private static RiverBoostPad gold;
        private static BoxCollider extraCollider;
        private static Vector3 initialTangent;
        private static float due, activation, entryTarget, initialHeading;
        private static int stage;
        private static bool started;
        private static double deadline;
        private static RiverBoostSettings Settings => RiverBoostSetup.GetSettings();
        private static float ExpectedSpeed => Settings.targetSpeed;
        private static string Report => RiverBoostSetup.ReportFolder + "/validation.txt";

        static RiverBoostPlaytest() => EditorApplication.update += Tick;

        [MenuItem("noddsay/Sandbox/River Boosts/Verify Boost Physics in Play Mode")]
        public static void RunInEditor() => Run(false);

        public static void RunBatch() => Run(true);

        private static void Run(bool exitEditor)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before verification.");
            RiverBoostSetup.VerifyLayouts();
            Directory.CreateDirectory(RiverBoostSetup.ReportFolder);
            File.WriteAllText(Report, "PASS: four centred prefab patterns, uniform lane names/spacing, scene water fit and shader compilation.\n");
            SessionState.SetBool(Background, Application.runInBackground);
            Application.runInBackground = true;
            SessionState.SetBool(Batch, exitEditor);
            SessionState.SetBool(Running, true);
            started = false;
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Begin()
        {
            // Preserve the user's scene on disk and in Edit mode; isolate its colliders only during this run.
            for (int i = 0; i < SceneManager.sceneCount; i++)
                foreach (var root in SceneManager.GetSceneAt(i).GetRootGameObjects()) root.SetActive(false);
            SceneManager.SetActiveScene(SceneManager.CreateScene("River boost physics verification"));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RiverBoostSetup.PrefabPath);
            gold = Object.Instantiate(prefab).GetComponent<RiverBoostPad>();
            gold.gameObject.SetActive(false);
            gold.FlowDirection = RiverBoostPad.Direction.Downstream;
            var hull = new GameObject("Boost verification hull");
            hull.transform.position = TropicalRiverCourse.CenterAtDistance(20f) + Vector3.up * .03f;
            var body = hull.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            hull.AddComponent<BoxCollider>().size = new Vector3(1.5f, .4f, 3f);
            boat = hull.AddComponent<KeyboardRowingBoat>();
            boat.KeyboardControl = false;
            var extra = new GameObject("Second hull collider");
            extra.transform.SetParent(hull.transform, false);
            extraCollider = extra.AddComponent<BoxCollider>();
            extraCollider.size = Vector3.one;
            extraCollider.enabled = false;
            ResetBoat(20f, 4f, 180f);
            float vertical = body.linearVelocity.y;
            Check(!boat.TryStartRiverBoost(false, float.NaN, Settings.duration), "Invalid target speeds are rejected before touching the Rigidbody.");
            Check(!boat.TryStartRiverBoost(false, 0f, Settings.duration) && !boat.TryStartRiverBoost(false, -Settings.targetSpeed, Settings.duration), "Zero or negative target speeds are rejected.");
            Check(!boat.TryStartRiverBoost(false, Settings.targetSpeed, float.PositiveInfinity), "Invalid durations are rejected before touching the Rigidbody.");
            Check(boat.TryStartRiverBoost(false, Settings.targetSpeed, Settings.duration), "Moving afloat hull activates a boost.");
            Near(boat.RiverBoostTargetSpeed, ExpectedSpeed, .001f, "4 m/s entry is set to the fixed target speed immediately (not entry x multiplier).");
            Check(Vector3.Dot(body.linearVelocity.normalized, initialTangent) > .999f, "Initial backward bow does not change downstream boost direction.");
            Near(body.linearVelocity.y, vertical, .0001f, "Activation preserves vertical velocity.");
            activation = Time.time;
            due = Time.time + .25f;
            stage = 0;
            started = true;
            deadline = EditorApplication.timeSinceStartup + 60;
        }

        private static void ResetBoat(float distance, float speed, float heading)
        {
            gold.gameObject.SetActive(false);
            boat.Restart();
            boat.Body.position = TropicalRiverCourse.CenterAtDistance(distance) + Vector3.up * .03f;
            initialTangent = TropicalRiverCourse.Project(boat.Body.position).Tangent;
            boat.Body.rotation = Quaternion.AngleAxis(heading, Vector3.up) * Quaternion.LookRotation(initialTangent);
            initialHeading = boat.Body.rotation.eulerAngles.y;
            boat.Body.linearVelocity = initialTangent * speed;
            boat.Body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        private static void Check(bool passed, string message)
        {
            File.AppendAllText(Report, (passed ? "PASS: " : "FAIL: ") + message + "\n");
            if (!passed) throw new Exception(message);
        }

        private static void Near(float value, float expected, float tolerance, string message) =>
            Check(Mathf.Abs(value - expected) <= tolerance, $"{message} actual={value:F4}, expected={expected:F4}");

        private static Vector3 PlanarVelocity => Vector3.ProjectOnPlane(boat.Body.linearVelocity, Vector3.up);
        private static Vector3 Route => TropicalRiverCourse.Project(boat.Body.position).Tangent;

        private static void Tick()
        {
            if (!SessionState.GetBool(Running, false) || EditorApplication.isCompiling) return;
            if (!EditorApplication.isPlaying) return;
            try
            {
                if (!started) { Begin(); return; }
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Boost verification timed out.");
                if (Time.time < due) return;
                switch (stage)
                {
                    case 0:
                        Near(boat.Speed, ExpectedSpeed, .04f, "Boost holds the fixed target speed against water drag.");
                        Check(Vector3.Dot(PlanarVelocity.normalized, Route) > .995f, "Boost follows the current route tangent.");
                        Near(Mathf.DeltaAngle(initialHeading, boat.Body.rotation.eulerAngles.y), 0f, .1f, "Boost does not turn the hull by itself.");
                        due = activation + Settings.duration * .88f; stage++; break;
                    case 1:
                        Check(boat.IsRiverBoostActive, "Boost stays active after leaving a tile.");
                        Near(boat.Speed, ExpectedSpeed, .04f, "Boost still holds the fixed target speed near the end of its duration.");
                        due = activation + Settings.duration + .08f; stage++; break;
                    case 2:
                        Check(!boat.IsRiverBoostActive && boat.Speed < ExpectedSpeed, "After 1.5 seconds normal drag resumes.");
                        ResetBoat(20f, 4f, 90f);
                        Check(boat.TryStartRiverBoost(true, Settings.targetSpeed, Settings.duration), "Red boost activates.");
                        Near(Vector3.Dot(PlanarVelocity, Route), -ExpectedSpeed, .001f, "Red reverses immediately at configured boost speed, independently of bow direction.");
                        due = Time.time + .25f; stage++; break;
                    case 3:
                        Near(boat.Speed, ExpectedSpeed, .04f, "Reverse boost holds its target speed.");
                        Check(Vector3.Dot(PlanarVelocity.normalized, Route) < -.995f, "Reverse boost follows the upstream route.");
                        Near(Mathf.DeltaAngle(initialHeading, boat.Body.rotation.eulerAngles.y), 0f, .1f, "Reverse boost preserves hull heading.");
                        Near(boat.Body.position.y - boat.SurfaceHeight, .03f, .12f, "Boost preserves buoyancy.");
                        float curve = (TropicalRiverCourse.IslandLoopStart + TropicalRiverCourse.IslandLoopEnd) * .5f;
                        ResetBoat(TropicalRiverCourse.DistanceAtParameter(curve), 7.5f, 90f);
                        boat.TryStartRiverBoost(false, Settings.targetSpeed, Settings.duration);
                        due = Time.time + .9f; stage++; break;
                    case 4:
                        Near(boat.Speed, ExpectedSpeed, .05f, "High-speed 7.5 m/s entry is driven to the same fixed target speed.");
                        Check(ExpectedSpeed <= 7.5f || boat.Speed > 7.5f + .1f, "A target above the ordinary cap bypasses the ordinary speed cap.");
                        Check(Vector3.Angle(initialTangent, Route) > 10f && Vector3.Dot(PlanarVelocity.normalized, Route) > .995f,
                            "A curved river updates the boost direction continuously.");
                        ResetBoat(20f, 4f, 180f);
                        boat.TryStartRiverBoost(false, Settings.targetSpeed, Settings.duration);
                        Check(boat.TryStroke(KeyboardRowingBoat.OarSide.Left), "Paddle input remains available during a boost.");
                        due = Time.time + .4f; stage++; break;
                    case 5:
                        float turn = Mathf.DeltaAngle(initialHeading, boat.Body.rotation.eulerAngles.y);
                        float movementTurn = Vector3.SignedAngle(Route, PlanarVelocity, Vector3.up);
                        Check(Mathf.Abs(turn) > 1f && Mathf.Abs(movementTurn) > 1f && Mathf.Sign(turn) == Mathf.Sign(movementTurn),
                            $"Paddle steering turns both hull and boosted movement: hull={turn:F2}, movement={movementTurn:F2} degrees.");
                        Near(boat.Speed, ExpectedSpeed, .04f, "Steering keeps the fixed target speed.");
                        boat.TryStartRiverBoost(true, Settings.targetSpeed, Settings.duration);
                        Near(boat.RiverBoostTargetSpeed, ExpectedSpeed, .001f, "Adjacent colour changes do not compound an active boost.");
                        Check(Vector3.Dot(PlanarVelocity.normalized, Route) < -.95f, "Adjacent red reverses the active guided movement.");
                        boat.Restart();
                        Check(!boat.IsRiverBoostActive, "Restart clears the boost.");
                        ResetBoat(20f, 0f, 0f);
                        Check(boat.TryStartRiverBoost(false, Settings.targetSpeed, Settings.duration), "A stationary hull activates a boost.");
                        Near(boat.RiverBoostTargetSpeed, ExpectedSpeed, .001f, "A stationary entry gets the same fixed target speed.");
                        due = Time.time + .3f; stage++; break;
                    case 6:
                        Near(boat.Speed, ExpectedSpeed, .04f, "A stationary entry is driven to the fixed target speed.");
                        Check(Vector3.Dot(PlanarVelocity.normalized, Route) > .995f, "A stationary forward entry moves downstream.");
                        Check(boat.TryStroke(KeyboardRowingBoat.OarSide.Left) && boat.TryStroke(KeyboardRowingBoat.OarSide.Right), "Both oars are accepted during a boost.");
                        due = Time.time + .25f; stage++; break;
                    case 7:
                        Near(boat.Speed, ExpectedSpeed, .04f, "Rowing during a boost does not accelerate past the fixed target speed.");
                        ResetBoat(20f, 1.5f, 90f);
                        Check(boat.TryStartRiverBoost(true, Settings.targetSpeed, Settings.duration), "A slow hull activates a red boost.");
                        due = Time.time + .3f; stage++; break;
                    case 8:
                        Near(boat.Speed, ExpectedSpeed, .04f, "A slow 1.5 m/s entry is driven to the same fixed target speed.");
                        Check(Vector3.Dot(PlanarVelocity.normalized, Route) < -.995f, "A slow red entry moves upstream.");
                        Check(boat.ApplyStun(KeyboardRowingBoat.StunSource.Siren, .4f) && !boat.IsRiverBoostActive, "A stun suspends the pad boost.");
                        Check(!boat.TryStartRiverBoost(false, Settings.targetSpeed, Settings.duration), "A stunned hull cannot start a boost.");
                        boat.ClearStun(KeyboardRowingBoat.StunSource.Siren);
                        ResetBoat(20f, 0f, 0f);
                        boat.Body.position += Vector3.up * 3f;
                        boat.Body.linearVelocity = initialTangent * 4f;
                        Check(!boat.TryStartRiverBoost(false, Settings.targetSpeed, Settings.duration), "An airborne hull cannot activate a water boost.");
                        ResetBoat(20f, 4f, 0f);
                        gold.transform.SetPositionAndRotation(TropicalRiverCourse.CenterAtDistance(20f) + Vector3.up * .22f, Quaternion.LookRotation(initialTangent));
                        gold.GetComponent<BoxCollider>().size = new Vector3(16f, 2.4f, 40f);
                        gold.gameObject.SetActive(true);
                        extraCollider.enabled = true;
                        due = Time.time + .12f; stage++; break;
                    case 9:
                        Check(boat.IsRiverBoostActive, "A real physics trigger activates the moving hull.");
                        entryTarget = boat.RiverBoostTargetSpeed;
                        Near(entryTarget, ExpectedSpeed, .001f, "A real trigger applies the fixed target speed, not the entry speed.");
                        activation = Time.time;
                        due = Time.time + .3f; stage++; break;
                    case 10:
                        Near(boat.RiverBoostTargetSpeed, entryTarget, .001f, "Repeated OnTriggerStay does not multiply speed again.");
                        extraCollider.enabled = false;
                        due = activation + Settings.duration + .15f; stage++; break;
                    case 11:
                        Check(!boat.IsRiverBoostActive, "Remaining inside the field does not extend the 1.5s timer; another collider exiting cannot rearm it.");
                        Near(boat.RiverBoostTargetSpeed, entryTarget, .001f, "Multiple hull colliders do not compound the boost.");
                        ResetBoat(20f, 4f, 0f);
                        gold.enabled = false;
                        gold.gameObject.SetActive(true);
                        due = Time.time + .25f; stage++; break;
                    case 12:
                        Check(!boat.IsRiverBoostActive, "A disabled tile cannot activate a boost.");
                        gold.gameObject.SetActive(false);
                        gold.enabled = true;
                        ResetBoat(20f, 0f, 0f);
                        gold.gameObject.SetActive(true);
                        due = Time.time + .2f; stage++; break;
                    default:
                        Check(boat.IsRiverBoostActive, "A fresh stationary tile entry activates through the real trigger.");
                        Near(boat.RiverBoostTargetSpeed, ExpectedSpeed, .001f, "A stationary trigger entry gets the fixed target speed.");
                        boat.RecoverToCourse();
                        Check(!boat.IsRiverBoostActive, "Recovery clears the boost.");
                        Finish(0); break;
                }
            }
            catch (Exception exception)
            {
                File.AppendAllText(Report, "FAIL: " + exception + "\n");
                Debug.LogException(exception);
                Finish(1);
            }
        }

        private static void Finish(int code)
        {
            File.AppendAllText(Report, code == 0 ? "ALL RIVER BOOST CHECKS PASSED\n" : "RIVER BOOST CHECKS FAILED\n");
            SessionState.SetBool(Running, false);
            Application.runInBackground = SessionState.GetBool(Background, false);
            if (SessionState.GetBool(Batch, false)) EditorApplication.Exit(code);
            else EditorApplication.isPlaying = false;
        }
    }
}
