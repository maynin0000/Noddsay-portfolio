using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    /// <summary>Batch regression fixture: real pickups/camera visibility and repeated bow requests, no webcam or art assets.</summary>
    [InitializeOnLoad]
    public static class VisionGameplayRegressionCheck
    {
        private const string Key = "Noddsay.GameplayRegression";
        private static readonly List<string> results = new List<string>();
        private static int stage;
        private static float due;
        private static double deadline;
        private static FakeMotionSource fake;
        private static VisionInputRouter router;
        private static VisionLowLogPassage passage;
        private static KeyboardRowingBoat boat;
        private static KeyboardRowingBoat boatB;
        private static LowLogObstacle log;
        private static int expired;
        static VisionGameplayRegressionCheck() => EditorApplication.update += Tick;

        public static void Verify()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run this fixture in a separate batch project.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }
        private static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying || Time.time < .1f) return;
            try
            {
                if (stage == 0)
                {
                    deadline = EditorApplication.timeSinceStartup + 30;
                    Setup(); stage++; due = Time.time + .2f; return;
                }
                if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Regression check timed out.");
                if (stage == 1 && boatB != null && !passage.IsPassing(1))
                    boatB.Body.linearVelocity = -TropicalRiverCourse.Project(boatB.Body.position).Tangent * .1f;
                if (Time.time < due) return;
                if (stage == 1)
                {
                    Check(router.HasSource, "fixture source connected");
                    Check(passage.IsPassing(0), "stopped boat near log receives bow request; position=" + boat.transform.position
                        + " round=" + router.Round + " afloat=" + boat.IsAfloat + " tracked=" + router.Status.people
                        + " speed=" + boat.Body.linearVelocity);
                    Check(fake.SimulateGesture(1) == 1 && !boat.IsDucking, "one person bow leaves partner pending");
                    Check(passage.IsPassing(1), "B receives requests despite small backward drift near log; velocity=" + boatB.Body.linearVelocity);
                    Check(fake.SimulateGesture(3) == 1 && !boatB.IsDucking && !boat.IsDucking, "3P bow affects only B left rower");
                    Check(fake.SimulateGesture(4) == 1 && boatB.IsDucking && !boat.IsDucking, "4P completes only B passage");
                    stage++; due = Time.time + 1.6f;
                }
                else if (stage == 2)
                {
                    Check(expired > 0 && !boat.IsDucking, "expiry clears partial pose instead of leaving an unusable request");
                    Check(boatB.IsDucking && passage.IsPassing(1), "A expiry does not cancel confirmed B passage");
                    Check(Vector3.Dot(boatB.Body.linearVelocity, TropicalRiverCourse.Project(boatB.Body.position).Tangent) > Read(passage, "approachSpeed"),
                        "confirmed B travels faster than approach speed");
                    Check(passage.IsPassing(0) && fake.SimulateGesture(1) == 1 && fake.SimulateGesture(2) == 1 && boat.IsDucking,
                        "same stopped boat can retry both bows after expiry");
                    MoveBoat(log.RouteDistance + Read(passage, "passDistance") + 1);
                    Move(boatB, log.RouteDistance + Read(passage, "passDistance") + 1);
                    stage++; due = Time.time + .2f;
                }
                else if (stage == 3)
                {
                    Check(!passage.IsPassing(0) && !boat.IsDucking, "passing log releases posture and input block");
                    Check(!passage.IsPassing(1) && !boatB.IsDucking, "B passage also releases after passing log");
                    log = NewLog(log.RouteDistance + 20);
                    MoveBoat(log.RouteDistance - 5);
                    Move(boatB, log.RouteDistance - 5);
                    stage++; due = Time.time + .2f;
                }
                else if (stage == 4)
                {
                    Check(passage.IsPassing(0) && fake.SimulateGesture(1) == 1 && fake.SimulateGesture(2) == 1 && boat.IsDucking,
                        "second obstacle accepts fresh bow inputs");
                    Check(passage.IsPassing(1) && fake.SimulateGesture(3) == 1 && fake.SimulateGesture(4) == 1 && boatB.IsDucking,
                        "B also accepts both bows at a second obstacle");
                    fake.Input.SetTracking(2, TrackingState.Lost);
                    stage++; due = Time.time + .2f;
                }
                else if (stage == 5)
                {
                    Check(!passage.IsPassing(0) && !boat.IsDucking, "tracking loss releases passage");
                    Check(passage.IsPassing(1) && boatB.IsDucking, "A tracking loss does not release B pose");
                    fake.Input.SetTracking(2, TrackingState.Tracked);
                    stage++; due = Time.time + .2f;
                }
                else if (stage == 6)
                {
                    Check(passage.IsPassing(0) && fake.SimulateGesture(1) == 1 && fake.SimulateGesture(2) == 1,
                        "tracking recovery accepts another attempt in same zone");
                    router.SetRound(RoundState.End);
                    stage++; due = Time.time + .2f;
                }
                else
                {
                    Check(!passage.IsPassing(0) && !boat.IsDucking, "round end clears bow state");
                    Check(!passage.IsPassing(1) && !boatB.IsDucking, "round end also clears B state");
                    Finish(true);
                }
            }
            catch (Exception e) { results.Add(e.ToString()); Finish(false); }
        }

        private static void Setup()
        {
            TestItems();
            var root = new GameObject("Bow fixture"); root.SetActive(false);
            fake = root.AddComponent<FakeMotionSource>();
            router = root.AddComponent<VisionInputRouter>(); router.MotionSourceComponent = fake;
            var driver = root.AddComponent<VisionTeamBoatDriver>(); driver.Router = router;
            passage = root.AddComponent<VisionLowLogPassage>(); passage.Driver = driver;
            Set(passage, "bowWindowSeconds", 1f); Set(passage, "maximumPassageSeconds", 10f);
            Set(passage, "approachSpeed", .4f); Set(passage, "confirmedSpeed", .6f);
            var actor = new GameObject("Fixture boat", typeof(Rigidbody), typeof(BoxCollider));
            actor.transform.SetParent(root.transform);
            boat = actor.AddComponent<KeyboardRowingBoat>(); boat.KeyboardControl = false;
            driver.SetBoat(0, boat);
            var actorB = new GameObject("Fixture boat B", typeof(Rigidbody), typeof(BoxCollider));
            actorB.transform.SetParent(root.transform);
            boatB = actorB.AddComponent<KeyboardRowingBoat>(); boatB.KeyboardControl = false;
            driver.SetBoat(1, boatB);
            log = NewLog(25);
            MoveBoat(20);
            Move(boatB, 20);
            boatB.Body.linearVelocity = -TropicalRiverCourse.Project(boatB.Body.position).Tangent * .1f;
            root.SetActive(true);
            MoveBoat(20);
            Move(boatB, 20);
            boatB.Body.linearVelocity = -TropicalRiverCourse.Project(boatB.Body.position).Tangent * .1f;
            router.RequestExpired += _ => expired++;
        }
        private static LowLogObstacle NewLog(float distance)
        {
            var obstacle = new GameObject("Fixture log", typeof(BoxCollider), typeof(LowLogObstacle));
            obstacle.GetComponent<BoxCollider>().isTrigger = true;
            obstacle.GetComponent<BoxCollider>().enabled = false; // Isolate request lifecycle from the separate collision penalty.
            var result = obstacle.GetComponent<LowLogObstacle>(); result.Configure(distance, 1);
            return result;
        }
        private static void MoveBoat(float distance)
        {
            Move(boat, distance);
        }
        private static void Move(KeyboardRowingBoat target, float distance)
        {
            float t = TropicalRiverCourse.ParameterAtDistance(distance);
            target.Body.position = TropicalRiverCourse.CenterAtDistance(distance) + Vector3.up * .03f
                + (target == boatB ? TropicalRiverCourse.Right(t) * 4.5f : Vector3.zero);
            target.Body.rotation = Quaternion.LookRotation(TropicalRiverCourse.Tangent(t));
            target.Body.linearVelocity = Vector3.zero; target.Body.angularVelocity = Vector3.zero;
        }

        private static void TestItems()
        {
            var a = ScriptableObject.CreateInstance<RaceTeamDefinition>();
            var b = ScriptableObject.CreateInstance<RaceTeamDefinition>();
            var inventoryA = Inventory(a); var inventoryB = Inventory(b);
            var zone = new GameObject("Fixture gate").AddComponent<ItemPickupZone>();
            var boxes = new[] { Box(zone), Box(zone), Box(zone) };
            var cameraA = new GameObject("Fixture camera A", typeof(Camera), typeof(RaceTeamCamera));
            var cameraB = new GameObject("Fixture camera B", typeof(Camera), typeof(RaceTeamCamera));
            cameraA.GetComponent<Camera>().enabled = cameraB.GetComponent<Camera>().enabled = false;
            cameraA.GetComponent<RaceTeamCamera>().Configure(inventoryA);
            cameraB.GetComponent<RaceTeamCamera>().Configure(inventoryB);
            boxes[1].SendMessage("OnTriggerEnter", inventoryA.GetComponent<Collider>());
            Check(zone.IsClaimedBy(a) && !zone.IsClaimedBy(b) && !boxes[1].IsAvailable && inventoryA.IsRouletteRolling,
                "A collects middle box through actual trigger; B remains eligible");
            Check(!boxes[1].GetComponent<Collider>().enabled && boxes[0].IsAvailable && boxes[2].IsAvailable,
                "only collected physical box is unavailable to both teams");
            Check(!zone.TryClaim(boxes[1], inventoryB) && !zone.TryClaim(boxes[0], Inventory(a)),
                "B cannot take A box; another inventory of A cannot claim gate again");
            Check(!boxes[0].IsVisibleTo(a) && !boxes[1].IsVisibleTo(a) && !boxes[2].IsVisibleTo(a), "all gate boxes hidden for A");
            Check(boxes[0].IsVisibleTo(b) && !boxes[1].IsVisibleTo(b) && boxes[2].IsVisibleTo(b), "B sees only uncollected boxes");
            Render(cameraA.GetComponent<Camera>());
            Check(AllHidden(boxes), "A camera hides remaining gate renderers");
            Render(cameraB.GetComponent<Camera>());
            Check(!Hidden(boxes[0]) && Hidden(boxes[1]) && !Hidden(boxes[2]), "B camera keeps two boxes visible in same frame");
            Check(boxes[0].GetComponent<Collider>().enabled, "camera visibility does not disable B pickup trigger");
            boxes[0].SendMessage("OnTriggerEnter", inventoryB.GetComponent<Collider>());
            Check(zone.IsClaimedBy(b) && inventoryB.IsRouletteRolling && !boxes[0].IsAvailable, "B can independently collect a remaining box");
            Render(cameraB.GetComponent<Camera>()); Check(AllHidden(boxes), "all gate boxes hidden for B after B pickup");
            Render(cameraA.GetComponent<Camera>()); Check(AllHidden(boxes), "A remains hidden after B pickup");
            // A taken box refills for the teams that have not claimed the gate; the claiming teams never see it again.
            var c = ScriptableObject.CreateInstance<RaceTeamDefinition>();
            Check(!boxes[1].IsVisibleTo(c) && boxes[2].IsVisibleTo(c), "C sees the untouched box but not the taken one before the refill");
            Refill(boxes[1]);
            Check(boxes[1].IsAvailable && boxes[1].GetComponent<Collider>().enabled && boxes[1].IsVisibleTo(c), "taken box refills for an unclaimed team");
            Check(!boxes[1].IsVisibleTo(a) && !boxes[1].IsVisibleTo(b), "refilled box stays hidden from the teams that claimed the gate");
            Render(cameraA.GetComponent<Camera>()); Check(AllHidden(boxes), "A camera still hides the refilled box");
            Render(cameraB.GetComponent<Camera>()); Check(AllHidden(boxes), "B camera still hides the refilled box");
            Check(!zone.TryClaim(boxes[1], Inventory(a)) && !zone.TryClaim(boxes[1], Inventory(b)) && boxes[1].IsAvailable, "claimed teams cannot take the refilled box");
            Check(zone.TryClaim(boxes[1], Inventory(c)) && !boxes[1].IsAvailable && zone.IsClaimedBy(c), "an unclaimed team collects the refilled box");
            var next = new GameObject("Fixture next gate").AddComponent<ItemPickupZone>(); var nextBox = Box(next);
            Check(!next.TryClaim(nextBox, inventoryA) && nextBox.IsAvailable && !next.IsClaimedBy(a), "busy inventory does not consume a new gate");
            Check(next.TryClaim(nextBox, Inventory(a)), "new gate has independent team claim state");
            typeof(ItemPickupBox).Assembly.GetType("Noddsay.Gameplay.ItemPickupVisibility").GetMethod("Restore", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        }
        private static ItemInventory Inventory(RaceTeamDefinition team)
        {
            var go = new GameObject("Fixture inventory", typeof(SphereCollider), typeof(ItemInventory));
            go.transform.position = Vector3.up * 1000;
            var inventory = go.GetComponent<ItemInventory>(); inventory.Team = team; return inventory;
        }
        private static ItemPickupBox Box(ItemPickupZone zone)
        {
            var go = new GameObject("Fixture box"); go.transform.SetParent(zone.transform);
            go.AddComponent<MeshRenderer>(); go.AddComponent<SphereCollider>();
            return go.AddComponent<ItemPickupBox>();
        }
        /// <summary>Moves the box's refill time into the past and runs its update, as the gate's refill delay would.</summary>
        private static void Refill(ItemPickupBox box)
        {
            typeof(ItemPickupBox).GetField("respawnAt", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(box, -1f);
            typeof(ItemPickupBox).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, null);
        }
        private static bool Hidden(ItemPickupBox box) => box.GetComponent<Renderer>().forceRenderingOff;
        private static bool AllHidden(ItemPickupBox[] boxes) { foreach (var box in boxes) if (!Hidden(box)) return false; return true; }
        private static void Render(Camera camera) => typeof(ItemPickupBox).Assembly.GetType("Noddsay.Gameplay.ItemPickupVisibility")
            .GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { camera });
        private static void Set(UnityEngine.Object target, string field, float value)
        { var data = new SerializedObject(target); data.FindProperty(field).floatValue = value; data.ApplyModifiedPropertiesWithoutUndo(); }
        private static float Read(UnityEngine.Object target, string field) => new SerializedObject(target).FindProperty(field).floatValue;
        private static void Check(bool passed, string label)
        { if (!passed) throw new Exception(label); results.Add("PASS " + label); }
        private static void Finish(bool passed)
        {
            SessionState.SetBool(Key, false);
            Directory.CreateDirectory("Artifacts/Vision179");
            File.WriteAllLines("Artifacts/Vision179/items-bow-regression.txt", results);
            Debug.Log("VISION179_ITEMS_BOW_" + (passed ? "PASS" : "FAIL") + " checks=" + results.Count);
            EditorApplication.Exit(passed ? 0 : 1);
        }
    }
}
