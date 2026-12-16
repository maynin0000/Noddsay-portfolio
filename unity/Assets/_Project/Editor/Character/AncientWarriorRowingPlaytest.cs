using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Exercises the existing gameplay entry points and measures the replacement's actual animated bones.</summary>
    [InitializeOnLoad]
    public static class AncientWarriorRowingPlaytest
    {
        private const string Flag = "Noddsay.WarriorPlaytest";
        private static string Output => SessionState.GetString(Flag + ".Output", "Artifacts/AncientWarrior");
        private static string ExpectedModel => SessionState.GetString(Flag + ".Model", "Ancient Warrior");
        private static Queue<(float delay, Action action)> steps;
        private static KeyboardRowingBoat boat;
        private static Animator left, right;
        private static Quaternion leftArm, rightArm, leftSpine, rightSpine;
        private static float due, oldTimeScale;
        private static bool oldBackground;
        private static int failures;
        private static Vector3 start;
        private static float maxGripError;
        private static int gripSamples;

        static AncientWarriorRowingPlaytest()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
                    EditorApplication.delayCall += Begin;
                if (state == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(Flag, false))
                    Finish("ABORTED");
            };
        }

        [MenuItem("noddsay/Characters/Validate Ancient Warrior Rowing (Play Mode)")]
        public static void Run()
        {
            RunFor(AncientWarriorRowingSetup.ScenePath, "Ancient Warrior", "Artifacts/AncientWarrior");
        }

        public static void RunFor(string scenePath, string modelName, string outputFolder)
        {
            if (EditorApplication.isPlaying || SceneManager.GetActiveScene().path != scenePath)
                throw new InvalidOperationException("Open " + scenePath + " and stop Play mode first.");
            SessionState.SetString(Flag + ".Output", outputFolder);
            SessionState.SetString(Flag + ".Model", modelName);
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "/playtest.txt", modelName + " runtime integration checks\n");
            SessionState.SetBool(Flag, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Begin()
        {
            try
            {
                oldBackground = Application.runInBackground;
                oldTimeScale = Time.timeScale;
                Application.runInBackground = true;
                Time.timeScale = 1;
                failures = 0;
                maxGripError = 0f;
                gripSamples = 0;
                boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
                var riders = Object.FindObjectsByType<RaftRider>();
                left = riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Left).GetComponentInChildren<Animator>();
                right = riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Right).GetComponentInChildren<Animator>();
                steps = new Queue<(float, Action)>();
                Add(1f, () =>
                {
                    Check(left.name == ExpectedModel && right.name == ExpectedModel, "Both active figures use " + ExpectedModel);
                    Check(left.isHuman && right.isHuman && left.avatar.isValid && right.avatar.isValid, "Both Humanoid avatars valid");
                    foreach (var a in new[] { left, right })
                    {
                        Check(a.GetCurrentAnimatorStateInfo(0).IsName("Sitting"), a.name + " plays Sitting");
                        Check(Quaternion.Angle(Bone(a, HumanBodyBones.LeftUpperLeg).rotation, Bone(a, HumanBodyBones.LeftLowerLeg).rotation) > 30,
                            "Retargeted sitting bends the knee");
                        foreach (var skin in a.GetComponentsInChildren<SkinnedMeshRenderer>())
                            Check(skin.sharedMaterials.All(m => m && m.shader.name == "Universal Render Pipeline/Lit" && m.GetTexture("_BaseMap")), "Textured URP material assigned");
                    }
                    Remember();
                    CheckGrip("initial seated pose");
                    start = boat.transform.position;
                    Check(boat.TryStroke(KeyboardRowingBoat.OarSide.Left), "Left forward stroke accepted");
                });
                Add(.12f, () =>
                {
                    Check(Quaternion.Angle(leftArm, Bone(left, HumanBodyBones.LeftUpperArm).localRotation) > 3f, "Left stroke moves warrior arm");
                    Check(Quaternion.Angle(rightArm, Bone(right, HumanBodyBones.LeftUpperArm).localRotation) < 1f, "Right arm stays at rest during left stroke");
                    Capture("left-stroke", true);
                });
                Add(.65f, () =>
                {
                    Check(Vector3.Distance(start, boat.transform.position) > .02f, "Stroke propels the raft");
                    Check(Quaternion.Angle(leftArm, Bone(left, HumanBodyBones.LeftUpperArm).localRotation) < 1f, "Left arm resets after stroke");
                    Capture("idle", true);
                    Capture("chase", false);
                    Check(boat.TryStroke(KeyboardRowingBoat.OarSide.Right, KeyboardRowingBoat.StrokeDirection.Backward), "Right backward stroke accepted");
                });
                Add(.12f, () =>
                {
                    Check(Quaternion.Angle(rightArm, Bone(right, HumanBodyBones.LeftUpperArm).localRotation) > 3f, "Backward stroke moves right warrior arm");
                    Capture("right-backstroke", true);
                });
                Add(.65f, () => boat.SetDucking(KeyboardRowingBoat.OarSide.Left, true));
                Add(.4f, () =>
                {
                    Check(Quaternion.Angle(leftSpine, Bone(left, HumanBodyBones.Spine).localRotation) > 25f, "Left warrior folds torso when ducking");
                    Check(Quaternion.Angle(rightSpine, Bone(right, HumanBodyBones.Spine).localRotation) < 1f, "Right warrior remains upright");
                    Capture("duck", true);
                    boat.SetDucking(KeyboardRowingBoat.OarSide.Left, false);
                    boat.SetDucking(KeyboardRowingBoat.OarSide.Right, true);
                });
                Add(.4f, () =>
                {
                    Check(Quaternion.Angle(rightSpine, Bone(right, HumanBodyBones.Spine).localRotation) > 25f, "Right warrior folds torso independently");
                    boat.SetDucking(KeyboardRowingBoat.OarSide.Right, false);
                });
                Add(.4f, () =>
                {
                    Check(Quaternion.Angle(leftSpine, Bone(left, HumanBodyBones.Spine).localRotation) < 1f && Quaternion.Angle(rightSpine, Bone(right, HumanBodyBones.Spine).localRotation) < 1f,
                        "Both torsos reset without accumulating rotation");
                    CheckGrip("after duck recovery");
                });
                Add(.2f, () => SwapFigures("Ancient Warrior"));
                Add(.3f, () =>
                {
                    CheckGrip("swapped to Ancient Warrior");
                    Capture("grip-ancient-warrior", true);
                    boat.TryStroke(KeyboardRowingBoat.OarSide.Left);
                    boat.TryStroke(KeyboardRowingBoat.OarSide.Right);
                });
                Add(.8f, () => SwapFigures("Free Pack - Stick Man"));
                Add(.3f, () =>
                {
                    CheckGrip("swapped to Stick Man");
                    Capture("grip-stickman", true);
                    boat.TryStroke(KeyboardRowingBoat.OarSide.Left, KeyboardRowingBoat.StrokeDirection.Backward);
                    boat.TryStroke(KeyboardRowingBoat.OarSide.Right, KeyboardRowingBoat.StrokeDirection.Backward);
                });
                Add(.8f, () => SwapFigures(ExpectedModel));
                Add(.3f, () =>
                {
                    CheckGrip("swapped back to " + ExpectedModel);
                    Capture("grip-final", true);
                    Check(gripSamples > 20 && maxGripError < .02f, "Hands stay within 2cm of the shaft across all frames and character swaps");
                    File.AppendAllText(Output + "/playtest.txt", $"GRIP samples={gripSamples}, maximumPalmGap={maxGripError:F6}m\n");
                    boat.Restart();
                    Finish(failures == 0 ? "PASS: all character checks passed" : "FAILURES: " + failures);
                    EditorApplication.isPlaying = false;
                });
                due = Time.time + steps.Peek().delay;
                EditorApplication.update += Tick;
            }
            catch (Exception e) { Finish("ERROR: " + e); EditorApplication.isPlaying = false; }
        }

        private static Transform Bone(Animator a, HumanBodyBones bone) => a.GetBoneTransform(bone);
        private static void Remember()
        {
            leftArm = Bone(left, HumanBodyBones.LeftUpperArm).localRotation;
            rightArm = Bone(right, HumanBodyBones.LeftUpperArm).localRotation;
            leftSpine = Bone(left, HumanBodyBones.Spine).localRotation;
            rightSpine = Bone(right, HumanBodyBones.Spine).localRotation;
        }
        private static void Add(float delay, Action action) => steps.Enqueue((delay, action));
        private static void Check(bool passed, string message)
        {
            if (!passed) failures++;
            File.AppendAllText(Output + "/playtest.txt", (passed ? "PASS: " : "FAIL: ") + message + "\n");
        }
        private static void Tick()
        {
            if (EditorApplication.isPlaying && steps != null)
                foreach (var rider in Object.FindObjectsByType<RaftRider>())
                    if (rider.HasPaddleGrip)
                    {
                        maxGripError = Mathf.Max(maxGripError, rider.LeftHandGripError, rider.RightHandGripError);
                        gripSamples++;
                    }
            if (!EditorApplication.isPlaying || steps == null || steps.Count == 0 || Time.time < due) return;
            try
            {
                steps.Dequeue().action();
                if (steps != null && steps.Count > 0) due = Time.time + steps.Peek().delay;
            }
            catch (Exception e) { Finish("ERROR: " + e); EditorApplication.isPlaying = false; }
        }

        private static void CheckGrip(string state)
        {
            foreach (var rider in Object.FindObjectsByType<RaftRider>())
                Check(rider.HasPaddleGrip && rider.LeftHandGripError < .02f && rider.RightHandGripError < .02f,
                    state + ": " + rider.Side + " both palms touch the shaft");
        }

        private static void SwapFigures(string modelName)
        {
            var riders = Object.FindObjectsByType<RaftRider>();
            foreach (var rider in riders)
            {
                var animators = rider.GetComponentsInChildren<Animator>(true);
                var target = animators.FirstOrDefault(a => a.name == modelName);
                if (!target) throw new InvalidOperationException("Missing comparison model: " + modelName);
                foreach (var a in animators) a.gameObject.SetActive(a == target);
            }
            left = riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Left).GetComponentInChildren<Animator>();
            right = riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Right).GetComponentInChildren<Animator>();
        }
        private static void Finish(string message)
        {
            File.AppendAllText(Output + "/playtest.txt", message + "\n");
            SessionState.SetBool(Flag, false);
            EditorApplication.update -= Tick;
            steps = null;
            Application.runInBackground = oldBackground;
            Time.timeScale = oldTimeScale;
            Debug.Log("WARRIOR_PLAYTEST: " + message);
        }

        private static void Capture(string name, bool close)
        {
            ValidateGeometry(name);
            ValidateArmPose(name);
            CaptureView(name, close, 0);
            if (close)
            {
                CaptureView(name + "-front", true, 1);
                CaptureView(name + "-side", true, 2);
            }
        }

        private static void ValidateArmPose(string pose)
        {
            foreach (var rider in Object.FindObjectsByType<RaftRider>())
            {
                var animator = rider.GetComponentInChildren<Animator>();
                var lu = Bone(animator, HumanBodyBones.LeftUpperArm);
                var ll = Bone(animator, HumanBodyBones.LeftLowerArm);
                var lh = Bone(animator, HumanBodyBones.LeftHand);
                var ru = Bone(animator, HumanBodyBones.RightUpperArm);
                var rl = Bone(animator, HumanBodyBones.RightLowerArm);
                var rh = Bone(animator, HumanBodyBones.RightHand);
                float leftBend = Vector3.Angle(ll.position - lu.position, lh.position - ll.position);
                float rightBend = Vector3.Angle(rl.position - ru.position, rh.position - rl.position);
                float leftForward = Vector3.Dot(lh.position - lu.position, rider.transform.forward);
                float rightForward = Vector3.Dot(rh.position - ru.position, rider.transform.forward);
                Check(leftBend > 8f && leftBend < 150f && rightBend > 8f && rightBend < 150f,
                    pose + ": elbows stay in a usable bend range");
                Check(Vector3.Dot(lh.position - rh.position, rider.transform.right) < .01f,
                    pose + ": hands do not cross over each other");
                if (!boat.IsRowerDucking(rider.Side))
                    Check(leftForward > .03f && rightForward > .03f, pose + ": both hands stay in front of their shoulders");
                File.AppendAllText(Output + "/playtest.txt", $"ARM {pose} {rider.Side}: elbowBend={leftBend:F1}/{rightBend:F1}deg, handsForward={leftForward:F3}/{rightForward:F3}m\n");
            }
        }

        private static void CaptureView(string name, bool close, int angle)
        {
            Camera camera = Camera.main;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            float fov = camera.fieldOfView;
            var target = camera.targetTexture;
            var active = RenderTexture.active;
            var rt = new RenderTexture(1280, 800, 24);
            var texture = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            try
            {
                if (close)
                {
                    Vector3 focus = boat.transform.TransformPoint(new Vector3(0f, 1.25f, -.65f));
                    camera.transform.position = boat.transform.TransformPoint(new Vector3(4.5f, 3.2f, 6f));
                    if (angle == 1) camera.transform.position = boat.transform.TransformPoint(new Vector3(0f, 1.7f, 4.4f));
                    if (angle == 2)
                    {
                        camera.transform.position = boat.transform.TransformPoint(new Vector3(4.7f, 1.9f, .9f));
                        focus = boat.transform.TransformPoint(new Vector3(.8f, 1.15f, -.65f));
                    }
                    camera.transform.LookAt(focus);
                    camera.fieldOfView = 40f;
                }
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                texture.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", texture.EncodeToPNG());
            }
            finally
            {
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.fieldOfView = fov;
                camera.targetTexture = target;
                RenderTexture.active = active;
                Object.DestroyImmediate(texture);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        private static void ValidateGeometry(string pose)
        {
            // Measure deformed geometry rather than the renderer's cached bind-pose bounds.
            foreach (var animator in new[] { left, right })
                foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = new Mesh();
                    try
                    {
                        // Keep baked vertices in renderer-local units before TransformPoint;
                        // the supplied FBX has a scaled, rotated mesh child.
                        skin.BakeMesh(mesh, true);
                        var vertices = mesh.vertices;
                        bool finite = true;
                        float radius = 0f, longest = 0f;
                        Vector3 hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            Vector3 v = skin.transform.TransformPoint(vertices[i]);
                            finite &= float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
                            radius = Mathf.Max(radius, Vector3.Distance(v, hips));
                        }
                        var triangles = mesh.triangles;
                        for (int i = 0; i < triangles.Length; i += 3)
                            for (int edge = 0; edge < 3; edge++)
                            {
                                Vector3 a = skin.transform.TransformPoint(vertices[triangles[i + edge]]);
                                Vector3 b = skin.transform.TransformPoint(vertices[triangles[i + (edge + 1) % 3]]);
                                longest = Mathf.Max(longest, Vector3.Distance(a, b));
                            }
                        Check(finite && radius < 5f, pose + ": finite mesh without distant exploded vertices");
                        File.AppendAllText(Output + "/playtest.txt", $"MESH {pose} {animator.GetComponentInParent<RaftRider>().Side}: vertices={vertices.Length}, radiusFromHips={radius:F3}m, longestTriangleEdge={longest:F3}m\n");
                    }
                    finally { Object.DestroyImmediate(mesh); }
                }
        }
    }
}
