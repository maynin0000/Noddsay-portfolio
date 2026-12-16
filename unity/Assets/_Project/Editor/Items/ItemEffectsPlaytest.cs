using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Noddsay.Core;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>
    /// Play-mode verification of the race items (S15P31A206-144) and the course-pad bow alignment in the real Stage01_River
    /// scene: the saved stage root, both rafts, the input rig with the keyboard fake source and the item effects, driven through
    /// the same APIs the HUD and the router use. Report: Artifacts/Items144/item-playtest.txt (PASS/FAIL lines, COMPLETE summary),
    /// captures wings.png and stun.png next to it when a GPU is available. Batch: -executeMethod Noddsay.Editor.ItemEffectsPlaytest.RunBatch
    /// (exit 0/1). Nothing is saved to the scene.
    /// </summary>
    [InitializeOnLoad]
    public static class ItemEffectsPlaytest
    {
        public const string ReportPath = "Artifacts/Items144/item-playtest.txt";
        private const string Running = "Noddsay.Items.Playtest.Running", Batch = "Noddsay.Items.Playtest.ExitEditor", Background = "Noddsay.Items.Playtest.Background";
        private static int stage, passed, failed;
        private static float due, stunStart, strikeAt, boostAt, speedBefore, lastYaw, maxYawStep, quietStart, entryError;
        private static bool started, sampling;
        private static RigidbodyConstraints constraintsB;
        private static double deadline;
        private static RaceStageRoot root;
        private static RaceSession race;
        private static RaceItemEffects items;
        private static FakeMotionSource fake;
        private static VisionInputRouter router;
        private static GameRules rules;
        private static KeyboardRowingBoat a, b;
        private static WingsLiftView liftA;
        private static StunDazeView dazeA, dazeB;
        private static RiverBoostPad gold, red;
        private static float hullOffsetA;
        private static int usedEvents, struckEvents, counteredEvents, requestId, dazeMeshesBefore, heldBeforeMotion, usedBeforeMotion;
        private static readonly List<Transform> liftedA = new List<Transform>();
        private static readonly List<Vector3> restA = new List<Vector3>();
        private static readonly List<MotionRequest> pending = new List<MotionRequest>();
        private static readonly List<string> lines = new List<string>();

        static ItemEffectsPlaytest() => EditorApplication.update += Tick;

        [MenuItem("noddsay/Items/Verify Item Effects in Play Mode")]
        public static void RunInEditor() => Run(false);

        /// <summary>Batch entry: the editor exits with 0 when every check passed, else 1.</summary>
        public static void RunBatch() => Run(true);

        private static void Run(bool exitEditor)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode before verification.");
            if (SceneManager.GetActiveScene().path != StagePromotion.StageScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) throw new InvalidOperationException("Save or discard the open scene first.");
                EditorSceneManager.OpenScene(StagePromotion.StageScenePath, OpenSceneMode.Single);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, "RUNNING\n");
            SessionState.SetBool(Background, Application.runInBackground);
            Application.runInBackground = true;
            SessionState.SetBool(Batch, exitEditor);
            SessionState.SetBool(Running, true);
            started = false;
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Check(bool ok, string message)
        {
            if (ok) passed++; else failed++;
            lines.Add((ok ? "PASS " : "FAIL ") + message);
            File.AppendAllText(ReportPath, (ok ? "PASS " : "FAIL ") + message + "\n");
            if (!ok) Debug.LogWarning("[ItemPlaytest] FAIL " + message);
        }
        private static void Require(bool ok, string message)
        {
            Check(ok, message);
            if (!ok) throw new InvalidOperationException(message);
        }
        private static void Near(float value, float expected, float tolerance, string message) =>
            Check(Mathf.Abs(value - expected) <= tolerance, message + $" (actual {value:F3}, expected {expected:F3})");
        private static void Note(string text) { lines.Add("NOTE " + text); File.AppendAllText(ReportPath, "NOTE " + text + "\n"); }

        private static ItemInventory Inventory(int team) => root.Inventory(team);
        private static Vector3 Planar(KeyboardRowingBoat boat) => Vector3.ProjectOnPlane(boat.Body.linearVelocity, Vector3.up);
        private static Vector3 RouteFlat(KeyboardRowingBoat boat) => Vector3.ProjectOnPlane(TropicalRiverCourse.Project(boat.Body.position).Tangent, Vector3.up).normalized;
        private static Vector3 ForwardFlat(KeyboardRowingBoat boat) => Vector3.ProjectOnPlane(boat.transform.forward, Vector3.up).normalized;
        private static float YawError(KeyboardRowingBoat boat) => Mathf.Abs(Vector3.SignedAngle(RouteFlat(boat), ForwardFlat(boat), Vector3.up));

        private static void Begin()
        {
            root = Object.FindFirstObjectByType<RaceStageRoot>();
            Require(root != null && root.IsComplete, "stage root present and complete");
            race = root.Race; items = root.Items; router = root.Router; rules = race != null ? race.Rules : null;
            Require(items != null, "stage root references RaceItemEffects (scene wiring)");
            Require(rules != null, "race session carries GameRules");
            Require(root.SelectInputSource(true), "keyboard fake source selected for the standalone run");
            fake = root.KeyboardSource;
            a = root.Boat(0); b = root.Boat(1);
            liftA = a.GetComponent<WingsLiftView>(); dazeA = a.GetComponent<StunDazeView>(); dazeB = b.GetComponent<StunDazeView>();
            Require(liftA != null && dazeA != null && dazeB != null && b.GetComponent<WingsLiftView>() != null, "both rafts carry WingsLiftView and StunDazeView (raft prefab wiring)");
            Require(liftA.Style != null && liftA.Style.wingMesh != null && liftA.Style.wingMaterial != null && liftA.Style.dazeMaterial != null, "ItemEffects style bound with wing mesh, wing material and daze material");
            usedEvents = struckEvents = counteredEvents = 0;
            items.Used += (team, item) => usedEvents++;
            items.Struck += (team, item) => struckEvents++;
            items.Countered += team => counteredEvents++;
            race.Hold();
            Require(race.Begin(), "race session began in the standalone stage");
            Require(!a.Body.isKinematic && a.enabled && !b.Body.isKinematic && b.enabled, "both rafts released for the race");
            quietStart = QuietStretch(48f);
            Note("quiet stretch for the item checks starts at " + quietStart.ToString("0.0") + " m");
            Place(a, quietStart); Place(b, quietStart + 8f);
            due = Time.time + .4f; stage = 0; started = true;
            deadline = EditorApplication.timeSinceStartup + 300;
        }

        /// <summary>Travelled distance of a stretch with no item gate, low log, crocodile or boost pad for <paramref name="length"/> metres.</summary>
        private static float QuietStretch(float length)
        {
            var hazards = new List<float>();
            foreach (var log in LowLogObstacle.Instances) hazards.Add(log.RouteDistance);
            foreach (var zone in Object.FindObjectsByType<ItemPickupZone>(FindObjectsSortMode.None)) hazards.Add(zone.RouteDistance);
            foreach (var pad in Object.FindObjectsByType<RiverBoostPad>(FindObjectsSortMode.None)) hazards.Add(TropicalRiverCourse.Project(pad.transform.position).Distance);
            foreach (var croc in Object.FindObjectsByType<CrocodileEncounter>(FindObjectsSortMode.None)) hazards.Add(croc.RouteDistance);
            float end = TropicalRiverCourse.ApproximateLength - 60f;
            for (float d = 15f; d < end; d += 1f)
            {
                bool clear = true;
                foreach (float h in hazards) if (h > d - 8f && h < d + length) { clear = false; break; }
                if (clear) return d;
            }
            return 15f;
        }

        private static void Place(KeyboardRowingBoat boat, float distance)
        {
            var body = boat.Body;
            body.position = TropicalRiverCourse.CenterAtDistance(distance) + Vector3.up * .05f;
            body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(distance)), Vector3.up).normalized);
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        private static void PlaceOnPad(KeyboardRowingBoat boat, RiverBoostPad pad, float headingOffset, float speed)
        {
            var body = boat.Body;
            Vector3 position = pad.transform.position;
            position.y = TropicalRiverCourse.Project(position).SurfaceHeight + .05f;
            Vector3 tangent = Vector3.ProjectOnPlane(TropicalRiverCourse.Project(position).Tangent, Vector3.up).normalized;
            body.position = position;
            body.rotation = Quaternion.AngleAxis(headingOffset, Vector3.up) * Quaternion.LookRotation(tangent);
            body.linearVelocity = tangent * speed; body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        /// <summary>Puts a specific item into an inventory through its own pickup and roulette path (editor-only reflection, like ItemGameplayChecks).</summary>
        private static void Grant(int team, RaceItemType item)
        {
            var inventory = Inventory(team);
            Require(inventory != null && inventory.TryCollectRandom(), "inventory of team " + (team + 1) + " accepts a pickup for " + item);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ItemInventory).GetField("pendingItem", flags).SetValue(inventory, item);
            typeof(ItemInventory).GetField("rouletteStartedAt", flags).SetValue(inventory, Time.time - 100f);
            typeof(ItemInventory).GetMethod("Update", flags).Invoke(inventory, null);
            Require(!inventory.IsRouletteRolling && inventory.ItemAt(inventory.Count - 1) == item, "team " + (team + 1) + " now holds " + item);
        }

        private static void CaptureRest()
        {
            liftedA.Clear(); restA.Clear();
            foreach (Transform child in a.transform)
            {
                if (child.GetComponentInChildren<Renderer>(true) == null) continue;
                bool physical = child.GetComponentsInChildren<Collider>(true).Any(c => c.enabled);
                if (!physical) { liftedA.Add(child); restA.Add(child.localPosition); }
            }
            hullOffsetA = a.GetComponent<BoxCollider>().bounds.center.y - a.Body.position.y;
        }

        private static bool RestRestored(out float error)
        {
            error = 0f;
            for (int i = 0; i < liftedA.Count; i++) error = Mathf.Max(error, (liftedA[i].localPosition - restA[i]).magnitude);
            return liftedA.Count > 0 && error < 1e-4f;
        }

        private static int DazeMeshes(KeyboardRowingBoat boat) =>
            boat.GetComponentsInChildren<MeshFilter>(true).Count(f => f.sharedMesh != null && f.sharedMesh.name.StartsWith("Daze"));

        /// <summary>Schedules a second pair of captures a few frames into the stun, once the effect rigs have settled.</summary>
        private static void ProbeRender(KeyboardRowingBoat boat)
        {
            probeBoat = boat; probeAt = Time.time + .4f; probeFrame = Time.frameCount + 2; probePending = true;
        }

        private static KeyboardRowingBoat probeBoat;
        private static float probeAt;
        private static int probeFrame;
        private static bool probePending;

        private static void LateProbe()
        {
            if (!probePending || Time.time < probeAt || Time.frameCount < probeFrame) return;
            probePending = false;
            CaptureFromFront(probeBoat, "stun-front-late.png");
            Capture(root.Camera(1), "stun-late.png");
        }

        /// <summary>Close-up from 3.5 m ahead of the hull looking back at the rowers' heads, independent of the chase camera framing.</summary>
        private static void CaptureFromFront(KeyboardRowingBoat boat, string file)
        {
            var go = new GameObject("Item playtest front camera");
            try
            {
                var cam = go.AddComponent<Camera>();
                var reference = root.Camera(1);
                if (reference != null) { cam.CopyFrom(reference); cam.rect = new Rect(0, 0, 1, 1); }
                cam.fieldOfView = 45f;
                Vector3 target = boat.Body.position + Vector3.up * 1.4f;
                cam.transform.position = target + boat.transform.forward * 3.5f + Vector3.up * .6f;
                cam.transform.LookAt(target);
                Capture(cam, file);
            }
            finally { Object.Destroy(go); }
        }

        private static void Capture(Camera cam, string file)
        {
            if (cam == null) { Note("no camera for " + file); return; }
            var rt = RenderTexture.GetTemporary(960, 540, 24); var previous = RenderTexture.active;
            var oldTarget = cam.targetTexture; var oldRect = cam.rect;
            try
            {
                cam.targetTexture = rt; cam.rect = new Rect(0, 0, 1, 1); cam.Render(); RenderTexture.active = rt;
                var shot = new Texture2D(960, 540, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); shot.Apply();
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(ReportPath), file), shot.EncodeToPNG());
                Object.Destroy(shot);
                Note("captured " + file);
            }
            catch (Exception e) { Note("capture of " + file + " failed: " + e.Message); }
            finally { cam.targetTexture = oldTarget; cam.rect = oldRect; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Running, false) || EditorApplication.isCompiling || !EditorApplication.isPlaying) return;
            try
            {
                if (!started) { Begin(); return; }
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Item verification timed out at stage " + stage);
                if (sampling && a != null)
                {
                    float yaw = a.Body.rotation.eulerAngles.y;
                    maxYawStep = Mathf.Max(maxYawStep, Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)));
                    lastYaw = yaw;
                }
                LateProbe();
                if (Time.time < due) return;
                Step();
            }
            catch (Exception e)
            {
                File.AppendAllText(ReportPath, "ERROR " + e + "\n");
                Debug.LogException(e);
                Finish(1);
            }
        }

        private static void Step()
        {
            var style = liftA.Style;
            switch (stage)
            {
                case 0:
                    Check(!items.TryUse(0) && usedEvents == 0 && items.NextItem(0) == RaceItemType.None, "A-1 empty inventory: the use is refused and nothing is spent");
                    Grant(0, RaceItemType.Wings); Grant(0, RaceItemType.Siren);
                    Check(items.NextItem(0) == RaceItemType.Wings && Inventory(0).Count == 2, "A-1 the oldest held item is the one a use spends");
                    CaptureRest();
                    // Wings fly the route at 12 m/s: B waits frozen behind A (no drift in the rapids) instead of in its path.
                    Place(b, quietStart - 6f); constraintsB = b.Body.constraints; b.Body.constraints = RigidbodyConstraints.FreezeAll;
                    Check(liftedA.Count >= 3 && liftedA.All(t => t.GetComponentsInChildren<Collider>(true).All(c => !c.enabled)), "A-2 lift targets are visual only (raft model, rowers, oars; no enabled collider)");
                    Check(root.Follow(0) != null && root.Follow(0).Target == a.transform, "A-2 the chase camera targets the hull root");
                    Check(items.TryUse(0) && usedEvents == 1 && a.IsWingsGranted && a.IsWingsActive && Inventory(0).Count == 1 && items.NextItem(0) == RaceItemType.Siren,
                        "A-1/A-2 wings use: effect applied and exactly one item spent, the siren stays held");
                    Check(!items.TryUse(0) && usedEvents == 1 && Inventory(0).Count == 1, "A-1 a repeated use inside the cooldown spends nothing");
                    due = Time.time + 1f; stage++; break;
                case 1:
                    Check(a.IsWingsActive && a.LeftStrokes + a.RightStrokes == 0 && a.Speed >= rules.WingsCruiseSpeed * .8f, $"A-2 the raft cruises without a stroke (speed {a.Speed:F2} m/s, cruise {rules.WingsCruiseSpeed:F2})");
                    Check(liftA.IsLifted && liftA.CurrentLift > .3f, $"A-2 the visual model hovers (lift {liftA.CurrentLift:F2} m)");
                    Check(liftedA.All(t => Mathf.Abs(t.localPosition.y - restA[liftedA.IndexOf(t)].y - liftA.CurrentLift) < 1e-3f), "A-2 raft model, rowers and oars rise by the same amount");
                    Near(a.GetComponent<BoxCollider>().bounds.center.y - a.Body.position.y, hullOffsetA, .02f, "A-2 the hull collider stays with the Rigidbody");
                    var heads = a.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(c => c.isTrigger && c.transform != a.transform);
                    Check(heads != null && heads.transform.localPosition == Vector3.zero, "A-2 the rower-head trigger is not lifted");
                    Check(root.Follow(0).Target == a.transform, "A-2 the camera target did not follow the visual lift");
                    Check(a.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh == style.wingMesh && f.gameObject.activeInHierarchy), "A-2 the wing model is shown on the raft");
                    Check(a.IsAfloat && Mathf.Abs(a.Submersion) < .5f, "A-2 the physical hull stays on the water");
                    Capture(root.Camera(0), "wings.png");
                    // A full 4 s flight at 12 m/s (48 m) would leave the quiet stretch over the sky river kicker: end it here and rest at the start.
                    a.StopWings(); Place(a, quietStart);
                    due = Time.time + style.fallSeconds + .5f; stage++; break;
                case 2:
                    Check(!a.IsWingsGranted && !liftA.IsLifted && liftA.CurrentLift == 0f, "A-2 the flight ended and the model descended");
                    Check(RestRestored(out float e2), $"A-2 visual children are back at their exact rest poses (max error {e2:E1})");
                    Check(a.TryStartWings(rules.WingsCruiseSpeed, rules.WingsDurationSeconds), "A-2 a second flight starts");
                    due = Time.time + .5f; stage++; break;
                case 3:
                    Check(liftA.IsLifted && liftA.CurrentLift > .1f, "A-2 the second flight lifts the model again");
                    Check(a.ApplyStun(KeyboardRowingBoat.StunSource.Siren, 1f) && !a.IsWingsGranted && a.IsDazed && a.IsStunnedBy(KeyboardRowingBoat.StunSource.Siren), "A-2 a stun ends the flight at once");
                    due = Time.time + style.fallSeconds + 1.2f; stage++; break;
                case 4:
                    bool restored4 = RestRestored(out float e4);
                    Check(!liftA.IsLifted && restored4, $"A-2 an interrupted flight restores the rest poses without accumulation (max error {e4:E1})");
                    Check(!a.IsDazed && !a.IsStunned, "A-3 a one-second stun has ended");
                    b.Body.constraints = constraintsB;
                    Place(a, quietStart); Place(b, quietStart + 8f);
                    Check(items.TryUse(0) && usedEvents == 2 && Inventory(0).Count == 0 && b.IsStunnedBy(KeyboardRowingBoat.StunSource.Siren) && !a.IsStunned && struckEvents == 1,
                        "A-3 siren use: the other team is stunned, the own team is not, one item spent");
                    Near(b.StunRemaining, rules.SirenStunSeconds, .1f, "A-3 the siren stun lasts the configured seconds");
                    Check(!b.TryStroke(KeyboardRowingBoat.OarSide.Left) && !b.TryStroke(KeyboardRowingBoat.OarSide.Right), "A-3 a stunned team cannot row");
                    stunStart = Time.time;
                    due = Time.time + .35f; stage++; break;
                case 5:
                    int riders = b.GetComponentsInChildren<RaftRider>(true).Length;
                    Check(dazeB.IsVisible && dazeB.RigCount == riders && riders == 2, $"A-4 the daze effect shows once per rower of the stunned raft ({dazeB.RigCount} rigs)");
                    dazeMeshesBefore = DazeMeshes(b);
                    Check(dazeMeshesBefore == riders * (style.starCount + style.birdCount + 1), "A-4 each rig has its stars, birds and ring");
                    Check(!dazeA.IsVisible, "A-4 the attacking team shows no daze");
                    Check(b.ApplyStun(KeyboardRowingBoat.StunSource.Siren, rules.SirenStunSeconds) && dazeB.RigCount == riders && DazeMeshes(b) == dazeMeshesBefore, "A-4 a repeated hit extends the stun without stacking effects");
                    Check(b.ApplyStun(KeyboardRowingBoat.StunSource.LightningArrow, 10f) && b.StunRemaining >= 9.5f, "A-3 a longer stun of another source extends the stun");
                    b.ClearStun(KeyboardRowingBoat.StunSource.LightningArrow);
                    Check(b.IsStunnedBy(KeyboardRowingBoat.StunSource.Siren) && b.StunRemaining <= rules.SirenStunSeconds && b.StunRemaining > 1f, "A-3 clearing the arrow leaves the siren stun untouched");
                    Capture(root.Camera(1), "stun.png");
                    for (int i = 0; i < dazeB.RigCount; i++)
                    {
                        var head = dazeB.RigHead(i);
                        Note($"daze rig {i}: orbit {dazeB.RigWorldPosition(i):F2}, head {(head ? head.position.ToString("F2") : "none")}, hull {b.Body.position:F2}, camera {root.Camera(1).transform.position:F2}");
                        Check(head != null && dazeB.RigWorldPosition(i).y > head.position.y + .8f && dazeB.RigWorldPosition(i).y < head.position.y + 2.2f, $"A-4 rig {i} orbits above the figure's head, not inside or far above it");
                    }
                    CaptureFromFront(b, "stun-front.png");
                    ProbeRender(b);
                    due = Time.time + rules.SirenStunSeconds + .5f; stage++; break;
                case 6:
                    Check(!b.IsDazed && !b.IsStunned, "A-3 the siren stun ended after its seconds");
                    Check(dazeB.Visibility == 0f && !b.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh != null && f.sharedMesh.name.StartsWith("Daze")), "A-4 the daze effect is hidden once the stun ends");
                    Check(b.TryStroke(KeyboardRowingBoat.OarSide.Left), "A-3 rowing resumes after the stun");
                    b.SetCrocodileHeld(true);
                    Check(b.IsStunned && !b.IsDazed, "A-4 a crocodile hold is not a daze");
                    due = Time.time + .3f; stage++; break;
                case 7:
                    Check(!dazeB.IsVisible, "A-4 the daze effect stays hidden during a crocodile hold");
                    b.SetCrocodileHeld(false);
                    Check(b.TryEscape() && b.IsEscapeHeld && !b.IsDazed, "A-4 the emergency-escape hold is not a daze");
                    due = Time.time + .3f; stage++; break;
                case 8:
                    Check(!dazeB.IsVisible, "A-4 the daze effect stays hidden during the escape hold");
                    due = Time.time + b.EscapeHoldRemaining + .3f; stage++; break;
                case 9:
                    Place(a, quietStart); Place(b, quietStart + 8f);
                    Grant(0, RaceItemType.LightningArrow);
                    Check(items.TryUse(0) && usedEvents == 3 && items.IsLightningStruck(1) && b.IsStunnedBy(KeyboardRowingBoat.StunSource.LightningArrow) && struckEvents == 2,
                        "A-5 lightning use: the other team is struck and stunned");
                    Check(b.IsStunned && !b.TryStroke(KeyboardRowingBoat.OarSide.Left), "A-5 the struck team is stopped during the defence time");
                    Grant(1, RaceItemType.LightningArrow);
                    Check(!items.CanUse(1) && !items.TryUse(1) && !items.IsLightningStruck(0)
                        && Inventory(1).Count == 1 && items.NextItem(1) == RaceItemType.LightningArrow && struckEvents == 2,
                        "A-5 the defending team's HUD/direct use cannot fire back or spend its item");
                    requestId = items.LightningRequest(1);
                    var code = items.LightningDefenceCode(1);
                    router.CopyPendingRequestsTo(pending);
                    var request = pending.FirstOrDefault(r => r.requestId == requestId);
                    Check(rules.LightningDefenseMotions.Contains(code), $"A-5 the asked defence ({code}) is one of the allowed motions");
                    Check(request != null && request.playerSlot == 0 && request.team == Team.B && request.motionCodes.Length == 1 && request.motionCodes[0] == code
                        && request.windowMs > 0 && request.windowMs <= Mathf.RoundToInt(rules.LightningDefenseWindowSeconds * 1000f),
                        "A-5 the team request (and so the guide) asks for exactly the one picked motion within the defence time");
                    fake.Input.DetectGesture(1, code); fake.Input.DetectGesture(2, code);
                    Check(items.IsLightningStruck(1) && items.LightningRequest(1) == requestId, "A-5 the attacking team's motions cannot defend the struck team");
                    fake.Input.DetectGesture(3, MotionCode.Bow); fake.Input.DetectGesture(4, MotionCode.Bow);
                    Check(items.IsLightningStruck(1) && items.LightningRequest(1) == requestId, "A-5 a motion outside the allowed defences does not free the team");
                    var unpicked = rules.LightningDefenseMotions.Where(c => c != code).ToArray();
                    if (unpicked.Length > 0)
                    {
                        fake.Input.DetectGesture(3, unpicked[0]); fake.Input.DetectGesture(4, unpicked[0]);
                        Check(items.IsLightningStruck(1) && items.LightningRequest(1) == requestId && counteredEvents == 0,
                            $"A-5 another allowed defence ({unpicked[0]}) that was not asked for does not free the team");
                    }
                    fake.Input.DetectGesture(3, code);
                    Check(items.IsLightningStruck(1) && !b.TryStroke(KeyboardRowingBoat.OarSide.Left), "A-5 one rower alone does not defend; the struck team still cannot row");
                    fake.Input.DetectGesture(4, code);
                    Check(counteredEvents == 1 && !items.IsLightningStruck(1) && !b.IsStunnedBy(KeyboardRowingBoat.StunSource.LightningArrow) && !router.IsRequestPending(requestId),
                        "A-5 both rowers' defence motion frees the team exactly once and ends the request");
                    fake.Input.DetectGesture(3, code); fake.Input.DetectGesture(4, code);
                    Check(counteredEvents == 1, "A-5 a repeated defence after the release counts nothing");
                    due = Time.time + rules.ItemUseCooldownSeconds + .2f; stage++; break;
                case 10:
                    Grant(0, RaceItemType.LightningArrow);
                    Check(items.TryUse(0) && items.IsLightningStruck(1), "A-5 a second arrow strikes again");
                    strikeAt = Time.time; requestId = items.LightningRequest(1);
                    due = strikeAt + rules.LightningDefenseWindowSeconds - .6f; stage++; break;
                case 11:
                    Check(items.IsLightningStruck(1) && b.IsStunnedBy(KeyboardRowingBoat.StunSource.LightningArrow) && b.IsStunned && counteredEvents == 1,
                        "A-5 an undefended team stays stopped until the defence time ends");
                    Check(items.LightningDefenceSecondsRemaining(1) > 0f && items.LightningDefenceSecondsRemaining(1) < 1f, "A-5 the defence time counts down from the strike");
                    due = strikeAt + rules.LightningDefenseWindowSeconds + .3f; stage++; break;
                case 12:
                    Check(!items.IsLightningStruck(1) && items.LightningRequest(1) == 0 && counteredEvents == 1, "A-5 the defence time ended without counting a defence");
                    Check(b.IsStunnedBy(KeyboardRowingBoat.StunSource.LightningArrow) && b.IsDazed && !b.TryStroke(KeyboardRowingBoat.OarSide.Left),
                        "A-5 failing to defend stuns the team (daze, no rowing) like the siren");
                    router.CopyPendingRequestsTo(pending);
                    Check(!pending.Any(r => r.playerSlot == 0 && r.team == Team.B), "A-5 no defence request remains after the defence time");
                    due = strikeAt + rules.LightningDefenseWindowSeconds + rules.SirenStunSeconds - .4f; stage++; break;
                case 13:
                    Check(b.IsStunnedBy(KeyboardRowingBoat.StunSource.LightningArrow), "A-5 the failure stun still runs just before the siren's seconds end");
                    due = strikeAt + rules.LightningDefenseWindowSeconds + rules.SirenStunSeconds + .4f; stage++; break;
                case 14:
                    Check(!b.IsStunned && !b.IsDazed && b.TryStroke(KeyboardRowingBoat.OarSide.Left), "A-5 the failure stun ends after the siren's seconds and rowing returns");
                    // A-1 standing use motion (S15P31A206-250): both rowers' use pose spends the oldest item; nothing is requested or clicked.
                    Place(a, quietStart); Place(b, quietStart + 8f);
                    Grant(0, RaceItemType.Wings); Grant(0, RaceItemType.Siren);
                    heldBeforeMotion = Inventory(0).Count; usedBeforeMotion = usedEvents;
                    due = Time.time + 1f; stage++; break;
                case 15:
                    router.CopyPendingRequestsTo(pending);
                    Check(!pending.Any(r => r.playerSlot == 0 ? r.team == Team.A : r.playerSlot <= 2),
                        "A-1 a resting team holding an item is asked for nothing (the use motion is standing)");
                    fake.Input.Row(1, RowState.Forward);
                    Check(fake.Input.GetRow(1) == RowState.Forward, "A-1 holding an item never pauses rowing input");
                    fake.Input.Row(1, RowState.None);
                    fake.Input.DetectGesture(1, MotionCode.Peek); fake.Input.DetectGesture(2, MotionCode.Peek);
                    Check(usedEvents == usedBeforeMotion && Inventory(0).Count == heldBeforeMotion, "A-1 another motion does not use an item");
                    fake.Input.DetectGesture(1, rules.ItemUseMotion);
                    Check(usedEvents == usedBeforeMotion && Inventory(0).Count == heldBeforeMotion, "A-1 one rower's use motion alone uses nothing");
                    fake.Input.DetectGesture(2, rules.ItemUseMotion);
                    Check(usedEvents == usedBeforeMotion + 1 && Inventory(0).Count == heldBeforeMotion - 1 && a.IsWingsGranted && items.NextItem(0) == RaceItemType.Siren,
                        "A-1 both rowers' use motion spends exactly the oldest item once through TryUse");
                    fake.Input.DetectGesture(1, rules.ItemUseMotion); fake.Input.DetectGesture(2, rules.ItemUseMotion);
                    Check(usedEvents == usedBeforeMotion + 1 && Inventory(0).Count == heldBeforeMotion - 1, "A-1 a repeated use motion inside the use cooldown spends nothing more");
                    a.StopWings(); Place(a, quietStart); // the flight was checked above; keep the team resting in the quiet stretch, clear of team B
                    due = Time.time + rules.ItemUseCooldownSeconds + .3f; stage++; break;
                case 16:
                    requestId = router.AllocateRequestId();
                    Check(router.Request(new MotionRequest { requestId = requestId, playerSlot = 0, team = Team.A, motionCodes = new[] { MotionCode.Bow }, windowMs = 4000 }),
                        "A-1 an obstacle prompt for the team is accepted");
                    fake.Input.DetectGesture(1, rules.ItemUseMotion); fake.Input.DetectGesture(2, rules.ItemUseMotion);
                    Check(usedEvents == usedBeforeMotion + 1 && Inventory(0).Count == heldBeforeMotion - 1 && router.IsRequestPending(requestId),
                        "A-1 the use motion during another motion prompt uses nothing and leaves that prompt alone");
                    router.Cancel(requestId);
                    due = Time.time + .2f; stage++; break;
                case 17:
                    fake.Input.DetectGesture(1, rules.ItemUseMotion); fake.Input.DetectGesture(2, rules.ItemUseMotion);
                    Check(usedEvents == usedBeforeMotion + 2 && Inventory(0).Count == heldBeforeMotion - 2 && b.IsStunnedBy(KeyboardRowingBoat.StunSource.Siren),
                        "A-1 once the prompt is gone the next use motion spends the siren once");
                    due = Time.time + rules.SirenStunSeconds + .3f; stage++; break;
                case 18:
                    b.SetCrocodileHeld(true);
                    Grant(0, RaceItemType.LightningArrow);
                    Check(!items.TryUse(0) && Inventory(0).Count == 1, "A-5 attacking a crocodile-held team is refused and the arrow is kept");
                    b.SetCrocodileHeld(false);
                    Check(items.TryUse(0) && items.IsLightningStruck(1), "A-5 the kept arrow strikes once the team is free");
                    Check(a.TryStartWings(rules.WingsCruiseSpeed, rules.WingsDurationSeconds), "A-2 wings granted before the abort");
                    race.Abort();
                    Check(race.State == RaceState.Holding && !items.IsLightningStruck(1) && !b.IsDazed && !a.IsWingsGranted, "A abort/restart clears hits, stuns and flights");
                    router.CopyPendingRequestsTo(pending);
                    Check(pending.Count == 0, "A abort cancels every pending request");
                    Require(race.Begin(), "race restarted for the pad checks");
                    due = Time.time + .3f; stage++; break;
                case 19:
                    var pads = Object.FindObjectsByType<RiverBoostPad>(FindObjectsSortMode.None).Where(p => p.Settings != null && p.isActiveAndEnabled).ToArray();
                    gold = pads.Where(p => !p.IsReverse).OrderByDescending(HazardGap).FirstOrDefault();
                    red = pads.Where(p => p.IsReverse).OrderByDescending(HazardGap).FirstOrDefault();
                    Require(gold != null && red != null, "stage has gold and red boost pads with settings");
                    Check(gold.HeadingFollowRate > 0f, $"B pad settings carry a bow follow rate ({gold.HeadingFollowRate:F0} deg/s)");
                    Note("gold pad " + gold.name + " @ " + TropicalRiverCourse.Project(gold.transform.position).Distance.ToString("0.0") + " m, red pad " + red.name + " @ " + TropicalRiverCourse.Project(red.transform.position).Distance.ToString("0.0") + " m");
                    PlaceOnPad(a, gold, 35f, 4f);
                    entryError = YawError(a);
                    Check(entryError > 25f, $"B the entry heading is off the route ({entryError:F1} deg)");
                    due = Time.time + .15f; stage++; break;
                case 20:
                    Require(a.IsRiverBoostActive, "B the gold pad boosted the moving hull");
                    boostAt = Time.time;
                    Check(YawError(a) < entryError, $"B alignment already began with the boost ({YawError(a):F1} deg left of {entryError:F1})");
                    due = Time.time + .45f; stage++; break;
                case 21:
                    float err1 = YawError(a);
                    Check(a.IsRiverBoostActive && err1 < 8f, $"B the bow turns onto the route within half a second ({err1:F1} deg)");
                    Check(Vector3.Dot(Planar(a).normalized, RouteFlat(a)) > .98f, "B the boosted movement follows the route tangent");
                    sampling = true; lastYaw = a.Body.rotation.eulerAngles.y; maxYawStep = 0f;
                    due = Time.time + .3f; stage++; break;
                case 22:
                    sampling = false;
                    Check(maxYawStep < 2.5f, $"B no jitter or runaway rotation while aligned (max {maxYawStep:F2} deg per frame)");
                    Check(YawError(a) < 4f, $"B the aligned heading holds ({YawError(a):F1} deg)");
                    Check(a.TryStroke(KeyboardRowingBoat.OarSide.Left), "B strokes are accepted during the pad boost");
                    due = Time.time + .35f; stage++; break;
                case 23:
                    float steer = Vector3.SignedAngle(RouteFlat(a), ForwardFlat(a), Vector3.up);
                    float move = Vector3.SignedAngle(RouteFlat(a), Planar(a), Vector3.up);
                    Check(a.IsRiverBoostActive && Mathf.Abs(steer) > 1f && Mathf.Abs(move) > .5f && Mathf.Sign(steer) == Mathf.Sign(move),
                        $"B paddle steering still turns the hull and the boosted movement (hull {steer:F2}, movement {move:F2} deg)");
                    due = boostAt + gold.Duration + .3f; stage++; break;
                case 24:
                    Check(!a.IsRiverBoostActive, "B the pad boost ended after its duration");
                    speedBefore = a.Speed;
                    Check(a.TryStroke(KeyboardRowingBoat.OarSide.Left) && a.TryStroke(KeyboardRowingBoat.OarSide.Right), "B strokes accepted after the boost");
                    due = Time.time + .3f; stage++; break;
                case 25:
                    Check(a.Speed > speedBefore + .3f, $"B normal rowing control returns after the boost ({speedBefore:F2} -> {a.Speed:F2} m/s)");
                    PlaceOnPad(a, red, 0f, 4f);
                    due = Time.time + .15f; stage++; break;
                case 26:
                    Require(a.IsRiverBoostActive, "B the red pad boosted the hull");
                    due = Time.time + .6f; stage++; break;
                case 27:
                    Check(YawError(a) < 10f, $"B on a red pad the bow keeps facing downstream, no 180 flip ({YawError(a):F1} deg)");
                    Check(Vector3.Dot(Planar(a).normalized, RouteFlat(a)) < -.9f, "B the red pad pushes the hull astern along the route");
                    Finish(failed == 0 ? 0 : 1); break;
            }
        }

        private static void Release1() { if (items.IsLightningStruck(1)) { var code = items.LightningDefenceCode(1); fake.Input.DetectGesture(3, code); fake.Input.DetectGesture(4, code); } }

        private static float HazardGap(RiverBoostPad pad)
        {
            float d = TropicalRiverCourse.Project(pad.transform.position).Distance, gap = float.PositiveInfinity;
            foreach (var log in LowLogObstacle.Instances) gap = Mathf.Min(gap, Mathf.Abs(log.RouteDistance - d));
            foreach (var croc in Object.FindObjectsByType<CrocodileEncounter>(FindObjectsSortMode.None)) gap = Mathf.Min(gap, Mathf.Abs(croc.RouteDistance - d));
            foreach (var zone in Object.FindObjectsByType<ItemPickupZone>(FindObjectsSortMode.None)) gap = Mathf.Min(gap, Mathf.Abs(zone.RouteDistance - d));
            return gap;
        }

        private static void Finish(int code)
        {
            string summary = $"COMPLETE: {passed + failed} checks, {failed} failures" + (code == 0 ? " · ALL ITEM CHECKS PASSED" : " · ITEM CHECKS FAILED");
            File.AppendAllText(ReportPath, summary + "\n");
            if (code == 0) Debug.Log("[ItemPlaytest] " + summary); else Debug.LogError("[ItemPlaytest] " + summary);
            SessionState.SetBool(Running, false);
            Application.runInBackground = SessionState.GetBool(Background, false);
            started = false; sampling = false;
            if (SessionState.GetBool(Batch, false)) EditorApplication.Exit(code);
            else EditorApplication.isPlaying = false;
        }
    }
}
