using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Exercises the actual trigger callback and saved burst, including its cleanup.</summary>
    [InitializeOnLoad]
    public static class ItemPickupEffectCheck
    {
        private const string Flag = "Noddsay.ItemPickupEffectCheck";
        private const string Report = "Artifacts/ItemPreview/pickup-effect-check.txt";
        private static int step;
        private static float due;
        private static ItemPickupBox box;
        private static ItemInventory inventory;
        private static ItemBoxBreakBurst burst;
        private static bool background;

        static ItemPickupEffectCheck()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Flag, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    background = Application.runInBackground;
                    Application.runInBackground = true;
                    step = 0; due = Time.time + .5f;
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.ExitingPlayMode)
                {
                    EditorApplication.update -= Tick;
                    SessionState.SetBool(Flag, false);
                    Application.runInBackground = background;
                }
            };
        }

        [MenuItem("noddsay/Items/Check Pickup Burst in Play Mode %#F4")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play mode first.");
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "Actual trigger and saved effect check\n");
            SessionState.SetBool(Flag, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }

        private static void Tick()
        {
            if (Time.time < due) return;
            try
            {
                if (step == 0)
                {
                    var actor = new GameObject("Pickup check actor", typeof(Rigidbody), typeof(SphereCollider), typeof(ItemInventory));
                    actor.transform.position = new Vector3(0,1000,0);
                    actor.GetComponent<Rigidbody>().isKinematic = true;
                    inventory = actor.GetComponent<ItemInventory>();
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ItemAssetBuilder.PrefabFolder + "/MysteryItemBox.prefab");
                    box = Object.Instantiate(prefab, actor.transform.position, Quaternion.identity).GetComponent<ItemPickupBox>();
                    Physics.SyncTransforms();
                    due = Time.time + .15f;
                }
                else if (step == 1)
                {
                    Check(!box.IsAvailable && inventory.IsRouletteRolling, "Trigger hides the box and starts roulette.");
                    burst = Object.FindObjectsByType<ItemBoxBreakBurst>().Single();
                    var systems = burst.GetComponentsInChildren<ParticleSystem>();
                    Check(systems.Length == 2 && systems.Sum(s => s.particleCount) > 0, "Glass panels and gold chips are emitted.");
                    CaptureBurst();
                    Check(burst.GetComponentsInChildren<Collider>().Length == 0, "Burst does not block the boat.");
                    foreach (var renderer in burst.GetComponentsInChildren<ParticleSystemRenderer>())
                        Check(EditorUtility.IsPersistent(renderer.mesh) && EditorUtility.IsPersistent(renderer.sharedMaterial), "Effect mesh and material are saved assets.");
                    due = Time.time + 1.7f;
                }
                else
                {
                    Check(burst == null, "Burst is removed after its lifetime.");
                    Check(inventory.Count == 1 && !inventory.IsRouletteRolling, "Exactly one item is awarded.");
                    File.AppendAllText(Report, "PASS\n");
                    Debug.Log("ITEM_PICKUP_EFFECT_CHECK_PASSED");
                    EditorApplication.isPlaying = false;
                }
                step++;
            }
            catch (Exception exception)
            {
                File.AppendAllText(Report, "FAIL " + exception + "\n");
                Debug.LogException(exception);
                EditorApplication.isPlaying = false;
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            File.AppendAllText(Report, "OK " + message + "\n");
        }

        private static void CaptureBurst()
        {
            var go = new GameObject("Burst check camera", typeof(Camera));
            var camera = go.GetComponent<Camera>();
            var target = new RenderTexture(768,768,24);
            var image = new Texture2D(768,768,TextureFormat.RGB24,false);
            var previous = RenderTexture.active;
            try
            {
                camera.enabled = false; camera.orthographic = true; camera.orthographicSize = 2f;
                camera.transform.position = burst.transform.position + new Vector3(0,1,-7);
                camera.transform.LookAt(burst.transform.position);
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.045f,.09f,.16f);
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
                camera.targetTexture = target;
                RenderPipeline.SubmitRenderRequest(camera,new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0,0,768,768),0,0); image.Apply();
                File.WriteAllBytes("Artifacts/ItemPreview/pickup-shards.png",image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous; target.Release();
                Object.DestroyImmediate(image); Object.DestroyImmediate(target); Object.DestroyImmediate(go);
            }
        }
    }
}
