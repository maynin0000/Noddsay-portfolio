using System;
using System.IO;
using System.Reflection;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Nodleihi;
using Noddsay.Nodleihi.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    [InitializeOnLoad]
    public static class FinishCottageViewReview
    {
        private const string Key = "Noddsay.FinishCottageViewReview";
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string Report => FinishCottagePlacement.Output + "/game-view-review.txt";
        private static float Finish => TropicalRiverCourse.Checkpoints[^1].Distance;
        private static NodleihiFlow flow;
        private static int phase;
        private static double started, due;

        static FinishCottageViewReview()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
                {
                    SessionState.EraseBool(Key);
                    phase = 0;
                    flow = null;
                    started = EditorApplication.timeSinceStartup;
                    due = 0;
                    EditorApplication.update += Tick;
                }
                if (change == PlayModeStateChange.ExitingPlayMode) EditorApplication.update -= Tick;
            };
        }

        [MenuItem("noddsay/Product/Review Finish House In Game")]
        public static void Run()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save scene edits before running the finish-house review.");
            }
            Directory.CreateDirectory(FinishCottagePlacement.Output);
            File.WriteAllText(Report, "Live stage and shared HUD. Test rafts are staged at the end of the course.\n");
            SessionState.SetBool(Key, true);
            try { StagePlaytestLauncher.RunScene(FinishCottagePlacement.ScenePath); }
            catch
            {
                SessionState.EraseBool(Key);
                throw;
            }
        }

        private static void Tick()
        {
            try
            {
                double now = EditorApplication.timeSinceStartup;
                if (now - started > 100) throw new TimeoutException("Finish-house game review timed out.");
                if (!flow) flow = Object.FindAnyObjectByType<NodleihiFlow>();
                if (!flow || (phase == 0 && (!flow.StageReady || !flow.RaceRunning)) || now < due) return;

                switch (phase)
                {
                    case 0:
                        for (int team = 0; team < flow.Stage.TeamCount; team++)
                        {
                            var boat = flow.Stage.Boat(team);
                            boat.enabled = false;
                            boat.Body.interpolation = RigidbodyInterpolation.None;
                            boat.Body.isKinematic = true;
                            SetPosition(boat, Finish - 3.5f, team);
                            SetBoatField(boat, "routeDistance", Finish - 3.5f);
                            flow.Stage.Follow(team).Snap();
                        }
                        due = now + 1.1;
                        break;
                    case 1:
                        Screenshot("finish-approach-gameplay.png");
                        due = now + .5;
                        break;
                    case 2:
                        for (int team = 0; team < flow.Stage.TeamCount; team++) CrossFinish(team);
                        due = now + .35;
                        break;
                    case 3:
                        CheckHouseInFrame();
                        Screenshot("finish-arrival-gameplay.png");
                        due = now + 1.18;
                        break;
                    case 4:
                        for (int team = 0; team < flow.Stage.TeamCount; team++)
                        {
                            var boat = flow.Stage.Boat(team);
                            Vector3 boatToCamera = flow.Stage.Camera(team).transform.position - boat.transform.position;
                            if (Vector3.Dot(boatToCamera, boat.transform.forward) <= 0f)
                                throw new InvalidOperationException("The finish reaction camera did not resume.");
                        }
                        File.AppendAllText(Report, "PASS both chase cameras returned to the rowers.\n");
                        due = now + 1.25;
                        break;
                    case 5:
                        if (flow.Current != NodleihiPage.Result)
                            throw new InvalidOperationException("The result screen did not open.");
                        File.AppendAllText(Report, "PASS normal results screen opened.\n");
                        EditorApplication.update -= Tick;
                        EditorApplication.isPlaying = false;
                        break;
                }
                phase++;
            }
            catch (Exception error)
            {
                File.AppendAllText(Report, "FAIL " + error + "\n");
                EditorApplication.update -= Tick;
                EditorApplication.isPlaying = false;
                Debug.LogException(error);
            }
        }

        private static void CrossFinish(int team)
        {
            var boat = flow.Stage.Boat(team);
            var boatType = typeof(KeyboardRowingBoat);
            boat.Body.isKinematic = false;
            boatType.GetProperty("PassedCheckpoints").SetValue(boat, boat.CheckpointCount - 1);
            SetBoatField(boat, "startedAt", Time.time - 10f);
            SetBoatField(boat, "routeDistance", Finish - .2f);
            SetBoatField(boat, "previousPhysicsPosition", PositionAt(Finish - .2f, team));
            SetPosition(boat, Finish + .2f, team);
            boatType.GetMethod("UpdateRouteProgress", PrivateInstance).Invoke(boat, new object[] { true });
            if (!boat.HasFinished) throw new InvalidOperationException("The existing finish plane did not register team " + team);
            boat.Body.isKinematic = true;
            flow.Stage.Follow(team).Snap();
        }

        private static void CheckHouseInFrame()
        {
            if (flow.Current != NodleihiPage.Race) throw new InvalidOperationException("The finish view was interrupted.");
            var scene = SceneManager.GetSceneByPath(FinishCottagePlacement.ScenePath);
            var house = Array.Find(scene.GetRootGameObjects(), root => root.name == FinishCottagePlacement.GroupName);
            Transform aim = house.transform.Find("Finish camera aim");
            for (int team = 0; team < flow.Stage.TeamCount; team++)
            {
                var point = flow.Stage.Camera(team).WorldToViewportPoint(aim.position);
                if (point.z <= 0 || Mathf.Abs(point.x - .5f) > .07f || Mathf.Abs(point.y - .5f) > .07f)
                    throw new InvalidOperationException("The finish house was not framed for team " + team);
                File.AppendAllText(Report, $"PASS team {team + 1} finished with house centred at {point}.\n");
            }
        }

        private static Vector3 PositionAt(float distance, int team)
        {
            float t = TropicalRiverCourse.ParameterAtDistance(distance);
            return TropicalRiverCourse.Center(t) + TropicalRiverCourse.Right(t) * (team == 0 ? -3.5f : 3.5f) + Vector3.up * .03f;
        }

        private static void SetPosition(KeyboardRowingBoat boat, float distance, int team)
        {
            var position = PositionAt(distance, team);
            var rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(distance)));
            boat.transform.SetPositionAndRotation(position, rotation);
            boat.Body.position = position;
            boat.Body.rotation = rotation;
            Physics.SyncTransforms();
        }

        private static void SetBoatField(KeyboardRowingBoat boat, string field, object value)
            => typeof(KeyboardRowingBoat).GetField(field, PrivateInstance).SetValue(boat, value);

        private static void Screenshot(string name)
            => ScreenCapture.CaptureScreenshot(Path.GetFullPath(FinishCottagePlacement.Output + "/" + name), 2);
    }
}
