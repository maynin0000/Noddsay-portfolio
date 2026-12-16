using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    [InitializeOnLoad]
    public static class CharacterPairRowingCheck
    {
        private const string Flag = "Noddsay.CharacterPairCheck";
        private const string Output = "Artifacts/CharacterPair";
        private static int step;
        private static float next;
        private static KeyboardRowingBoat boat;
        private static RaftRider[] riders;
        private static bool background;
        [Serializable] private sealed class AuthoredPose
        {
            public Vector3[] models = new Vector3[2], paddles = new Vector3[2], visuals = new Vector3[2];
            public float[] soles = new float[4];
        }
        private static AuthoredPose authored;

        static CharacterPairRowingCheck()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
                {
                    background = Application.runInBackground;
                    Application.runInBackground = true;
                    step = 0;
                    authored = JsonUtility.FromJson<AuthoredPose>(SessionState.GetString(Flag + ".pose", "{}"));
                    next = Time.time + 1f;
                    EditorApplication.update += Tick;
                }
                if (state == PlayModeStateChange.ExitingPlayMode && SessionState.GetBool(Flag, false))
                {
                    EditorApplication.update -= Tick;
                    SessionState.SetBool(Flag, false);
                    Application.runInBackground = background;
                }
            };
        }

        [MenuItem("noddsay/Characters/Check Char01 Char02 Pair %#F6")]
        public static void Run()
        {
            if (EditorApplication.isPlaying || SceneManager.GetActiveScene().path != CharacterPairRowingSetup.ScenePath)
                throw new InvalidOperationException("Open the saved CharacterPairRowingTest scene first.");
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "/playtest.txt", "Char01 + Char02 runtime check\n");
            boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
            riders = Object.FindObjectsByType<RaftRider>();
            foreach (var rider in riders)
                Require(!SceneVisibilityManager.instance.IsHidden(rider.GetComponentInChildren<Animator>().gameObject), rider.Side + " visible in Scene view.");
            authored = new AuthoredPose();
            foreach (var rider in riders)
            {
                int i = (int)rider.Side;
                var animator = rider.GetComponentInChildren<Animator>();
                authored.models[i] = animator.transform.localPosition;
                authored.paddles[i] = boat.GetOar(rider.Side).localPosition;
                authored.visuals[i] = boat.GetOar(rider.Side).GetComponentInChildren<MeshFilter>().transform.localPosition;
                authored.soles[i*2] = CharacterSeatInspection.Measure(animator,boat.transform,HumanBodyBones.LeftFoot).min.y;
                authored.soles[i*2+1] = CharacterSeatInspection.Measure(animator,boat.transform,HumanBodyBones.RightFoot).min.y;
            }
            SessionState.SetString(Flag + ".pose", JsonUtility.ToJson(authored));
            Capture("editor-front", new Vector3(0,3,7), new Vector3(0,1.45f,-.7f));
            SessionState.SetBool(Flag, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Tick()
        {
            if (Time.time < next) return;
            try
            {
                if (step == 0)
                {
                    boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
                    riders = Object.FindObjectsByType<RaftRider>();
                    Require(riders.Length == 2, "Exactly two rowers are active.");
                    Require(riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Left).GetComponentInChildren<Animator>().name == "Char01 Fixed", "Left keeps Char01.");
                    Require(riders.Single(r => r.Side == KeyboardRowingBoat.OarSide.Right).GetComponentInChildren<Animator>().name == "Char02", "Right uses Char02.");
                    Capture("seated", new Vector3(4.5f, 3.2f, 6f), new Vector3(0f, 1.25f, -.3f));
                    Capture("seated-side", new Vector3(5.4f, 2.5f, .7f), new Vector3(0f, 1.05f, .1f));
                    Capture("seated-front", new Vector3(0,3,7), new Vector3(0,1.45f,-.7f));
                    CheckLegsAndGrip();
                    Require(boat.TryStroke(KeyboardRowingBoat.OarSide.Right), "Char02 can start a rowing stroke.");
                    next = Time.time + .15f;
                }
                else if (step == 1)
                {
                    CheckLegsAndGrip();
                    Capture("rowing", new Vector3(4.5f, 3.2f, 6f), new Vector3(0f, 1.25f, -.3f));
                    next = Time.time + .7f;
                }
                else
                {
                    CheckLegsAndGrip();
                    File.AppendAllText(Output + "/playtest.txt", "PASS\n");
                    Debug.Log("CHARACTER_PAIR_CHECK_PASSED");
                    EditorApplication.update -= Tick;
                    EditorApplication.isPlaying = false;
                }
                step++;
            }
            catch (Exception exception)
            {
                File.AppendAllText(Output + "/playtest.txt", "FAIL " + exception + "\n");
                Debug.LogException(exception);
                EditorApplication.update -= Tick;
                EditorApplication.isPlaying = false;
            }
        }

        private static void CheckLegsAndGrip()
        {
            foreach (var rider in riders)
            {
                var animator = rider.GetComponentInChildren<Animator>();
                Require(animator.isHuman && animator.avatar.isValid, rider.Side + " Humanoid avatar valid.");
                int seat = (int)rider.Side;
                Require(Vector3.Distance(animator.transform.localPosition, authored.models[seat]) < .001f, rider.Side + " authored character offset preserved.");
                Require(Vector3.Distance(boat.GetOar(rider.Side).localPosition, authored.paddles[seat]) < .001f, rider.Side + " authored paddle pivot preserved.");
                Require(Vector3.Distance(boat.GetOar(rider.Side).GetComponentInChildren<MeshFilter>().transform.localPosition, authored.visuals[seat]) < .001f, rider.Side + " authored paddle visual offset preserved.");
                foreach (bool left in new[] { true, false })
                {
                    Transform hip = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                    Transform knee = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                    Transform foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    float bend = Vector3.Angle(knee.position - hip.position, foot.position - knee.position);
                    Require(bend < 5f, rider.Side + " knee stays extended: " + bend.ToString("F2"));
                    float forward = Vector3.Dot((foot.position - hip.position).normalized, boat.transform.forward);
                    Require(forward > .9f, "Feet point toward the bow: " + forward.ToString("F3"));
                    Bounds footBounds = CharacterSeatInspection.Measure(animator, boat.transform, left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                    float difference = footBounds.min.y - authored.soles[seat*2+(left?0:1)];
                    Require(Mathf.Abs(difference) < .005f, rider.Side + " authored foot height preserved: " + difference.ToString("F3"));
                }
                Require(rider.HasPaddleGrip && Mathf.Max(rider.LeftHandGripError, rider.RightHandGripError) < .15f,
                    rider.Side + " hands stay on paddle: " + rider.LeftHandGripError.ToString("F3") + "/" + rider.RightHandGripError.ToString("F3"));
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            File.AppendAllText(Output + "/playtest.txt", "OK " + message + "\n");
        }

        private static void Capture(string name, Vector3 position, Vector3 focus)
        {
            Camera camera = Camera.main;
            Vector3 oldPosition = camera.transform.position;
            Quaternion oldRotation = camera.transform.rotation;
            float oldFov = camera.fieldOfView;
            RenderTexture oldActive = RenderTexture.active;
            RenderTexture oldTarget = camera.targetTexture;
            var target = new RenderTexture(1280, 800, 24);
            var texture = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            try
            {
                camera.transform.position = boat.transform.TransformPoint(position);
                camera.transform.LookAt(boat.transform.TransformPoint(focus));
                camera.fieldOfView = 40f;
                camera.targetTexture = target;
                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", texture.EncodeToPNG());
            }
            finally
            {
                camera.transform.SetPositionAndRotation(oldPosition, oldRotation);
                camera.fieldOfView = oldFov;
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(texture);
            }
        }
    }
}
