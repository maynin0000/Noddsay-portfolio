using System;
using System.Linq;
using Noddsay.Christmas;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        private const string SledFolder = Art + "/Sled";
        private const string SledName = "Christmas sled | wooden deck on red runners";
        /// <summary>Deck top of the hidden raft in the boat's space: the crew, seats and oars were authored for it.</summary>
        private const float RaftDeckTop = .594f;
        /// <summary>Sled model scale in mesh axes (X length, Y width, Z height): about 5 m long, 2.8 m wide, 1.2 m tall.</summary>
        private static readonly Vector3 SledScale = new Vector3(5.06f, 5.06f, 4.14f);

        /// <summary>Replaces the raft hull of both Christmas boats with the sled model. Safe to run again.</summary>
        [MenuItem("noddsay/Christmas/4 Swap rafts for sleds")]
        public static void InstallSleds()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Stop Play and open " + ScenePath + " as the active scene.");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(SledFolder + "/ChristmasSled.fbx");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SledFolder + "/Christmas sled.mat");
            if (!model || !material) throw new InvalidOperationException("Sled model or material missing in " + SledFolder);
            var motors = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ChristmasBoatMotor>(true)).ToArray();
            if (motors.Length != 2) throw new InvalidOperationException("Expected two Christmas boats, found " + motors.Length);
            foreach (var motor in motors)
            {
                var boat = motor.transform;
                var raft = boat.Find("Low Poly Raft");
                // Rebuilt every run so a new size applies; the crew rides up or down by the change in deck height.
                var previous = boat.Find(SledName);
                float oldTop = previous ? SledDeckTop(boat, previous) : RaftDeckTop;
                if (previous) Object.DestroyImmediate(previous.gameObject);
                {
                    var sled = (GameObject)PrefabUtility.InstantiatePrefab(model, boat);
                    sled.name = SledName;
                    foreach (var renderer in sled.GetComponentsInChildren<Renderer>(true)) renderer.sharedMaterial = material;
                    // The runners curl up at the model's +X end: turn that end to the boat's bow (+Z).
                    // The FBX root carries the -90 degree X import rotation (mesh Z is up), so turn on top of it
                    // and scale in mesh axes: X length, Y width, Z height.
                    sled.transform.localRotation = Quaternion.Euler(0f, -90f, 0f) * sled.transform.localRotation;
                    sled.transform.localScale = SledScale;
                    var local = LocalBounds(boat, sled);
                    // Runners on the ice; deck centred under the side-by-side crew.
                    sled.transform.localPosition += new Vector3(-local.center.x, -.02f - local.min.y, -.55f - local.center.z);
                    local = LocalBounds(boat, sled);
                    var hull = boat.GetComponent<BoxCollider>();
                    if (hull) { hull.center = local.center; hull.size = local.size; }
                    float lift = SledDeckTop(boat, sled.transform) - oldTop;
                    foreach (Transform child in boat)
                        if (child != raft && child != sled.transform) child.localPosition += Vector3.up * lift;
                }
                if (raft) raft.gameObject.SetActive(false);
                // Course-motor boats seat their figures on a flat deck at RaftRider.deckSeatHeight (the carpet's .43).
                // Seat them on the sled's slats instead, pressing 2 cm in like on the carpet.
                float deckTop = SledDeckTop(boat, boat.Find(SledName));
                foreach (var rider in boat.GetComponentsInChildren<Noddsay.Gameplay.RaftRider>(true))
                {
                    var data = new SerializedObject(rider);
                    data.FindProperty("deckSeatHeight").floatValue = deckTop - .02f;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                // Stand the boat on its start mark at ice level so the edited scene matches the race start.
                float lane = new SerializedObject(motor).FindProperty("startLane").floatValue;
                boat.SetPositionAndRotation(ChristmasCourse.At(ChristmasCourse.Start) + Vector3.right * lane + Vector3.up * .05f, Quaternion.identity);
                boat.name = boat.name.Replace("raft", "sled");
                EditorUtility.SetDirty(boat.gameObject);
            }
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("CHRISTMAS_SLEDS_READY " + string.Join(", ", motors.Select(m => m.name)));
        }

        /// <summary>Highest slat point under the two side-by-side seats, in the boat's space.</summary>
        private static float SledDeckTop(Transform boat, Transform sled)
        {
            float top = float.MinValue;
            foreach (var filter in sled.GetComponentsInChildren<MeshFilter>(true))
            {
                var toBoat = boat.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    Vector3 p = toBoat.MultiplyPoint3x4(vertex);
                    if (Mathf.Abs(p.x) < .9f && p.z > -1.6f && p.z < -.7f) top = Mathf.Max(top, p.y);
                }
            }
            if (top == float.MinValue) throw new InvalidOperationException("No sled deck found under the seats of " + boat.name);
            return top;
        }

        private static Bounds LocalBounds(Transform space, GameObject target)
        {
            var renderers = target.GetComponentsInChildren<MeshFilter>(true);
            var bounds = new Bounds(); bool first = true;
            foreach (var filter in renderers)
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    Vector3 p = space.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; } else bounds.Encapsulate(p);
                }
            return bounds;
        }
    }
}
