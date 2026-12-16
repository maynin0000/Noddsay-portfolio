using System;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Uses the textured landmarks already authored for the 182 desert course.</summary>
    public static class MapSelectionDesertLandmarks
    {
        public const string RootName = "Desert landmarks · original 182 models";
        public const string Source = "Assets/_Project/Art/Maps/DesertCarpet/ImportedLandmarks/";
        public const string PyramidModel = Source + "Pyramid/tripo_convert_808e2f86-561f-4067-a475-2d0cc5ebb538.fbx";
        public const string SphinxModel = Source + "Sphinx/tripo_convert_9e67a9e3-362d-4212-9fca-a1d50150a5a6.fbx";

        public static void Apply(MapDioramaRig rig)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before replacing desert landmarks.");
            if (!rig) throw new ArgumentNullException(nameof(rig));
            var desert = rig.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("02 • Helios' dunes"));
            if (!desert) throw new InvalidOperationException("The existing desert island could not be found.");
            // Validate the full source before removing any previous placement.
            RequireAsset<GameObject>(PyramidModel);
            RequireAsset<GameObject>(SphinxModel);
            RequireAsset<Material>(Source + "Pyramid/Landmark_URP.mat");
            RequireAsset<Material>(Source + "Sphinx/Landmark_URP.mat");

            foreach (var child in desert.Cast<Transform>().ToArray())
                if (child.name == RootName || child.name == "Great pyramid • sunlit cut stone" ||
                    child.name == "Companion pyramid" || child.name == "Distant buried pyramid")
                    Object.DestroyImmediate(child.gameObject);

            var root = new GameObject(RootName).transform;
            root.SetParent(desert, false);
            root.gameObject.layer = 29;

            // The hero keeps roughly the former silhouette height but now has its real carved stone texture.
            PlaceModel(PyramidModel, Source + "Pyramid/Landmark_URP.mat", root, "Pyramid temple · carved original",
                new Vector2(4.6f, 5.2f), 8.5f, 12, Quaternion.Euler(-90, 180, 0), .90f);
            PlaceModel(PyramidModel, Source + "Pyramid/Landmark_URP.mat", root, "Companion temple · carved original",
                new Vector2(-4.5f, 8), 4.6f, -18, Quaternion.Euler(-90, 180, 0), 1.0f);
            var sphinx = PlaceModel(SphinxModel, Source + "Sphinx/Landmark_URP.mat", root, "Sphinx guardian · original sculpture",
                new Vector2(3.4f, -4.0f), 3.7f, -12,
                new Quaternion(-.48249283f, .51691455f, .4824919f, .51691556f), .65f);

            // Remove only the small generated wayfinders if they now intersect the original sculpture.
            Bounds sculpture = BoundsOf(sphinx);
            sculpture.Expand(.3f);
            foreach (var child in desert.Cast<Transform>().Where(t => t.name == "Gold tipped wayfinder").ToArray())
                if (sculpture.Intersects(BoundsOf(child.gameObject))) Object.DestroyImmediate(child.gameObject);
            if (rig.TryGetComponent<MapSelectionWorldLighting>(out var lighting)) lighting.Apply();
            EditorUtility.SetDirty(rig);
        }

        /// <summary>Sets a landmark's horizontal centre and lowest rendered point, independent of FBX pivots.</summary>
        public static GameObject PlaceModel(string modelPath, string materialPath, Transform parent, string name,
            Vector2 centre, float height, float yaw, Quaternion sourceOrientation, float burial)
        {
            var source = RequireAsset<GameObject>(modelPath);
            var material = RequireAsset<Material>(materialPath);
            var instance = Object.Instantiate(source, parent, false);
            instance.name = name;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * sourceOrientation;
            instance.transform.localScale = Vector3.one;
            foreach (var component in instance.GetComponentsInChildren<Component>(true))
            {
                if (component is MonoBehaviour || component is Collider || component is Rigidbody ||
                    component is AudioSource || component is AudioListener || component is Camera ||
                    component is Light || component is Animator || component is Animation)
                    Object.DestroyImmediate(component);
            }
            foreach (var child in instance.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 29;
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterials = Enumerable.Repeat(material, renderer.sharedMaterials.Length).ToArray();

            Bounds bounds = BoundsOf(instance);
            instance.transform.localScale *= height / Mathf.Max(.001f, bounds.size.y);
            bounds = BoundsOf(instance);
            Vector3 foot = parent.TransformPoint(new Vector3(centre.x, GroundHeight(centre.x, centre.y) - burial, centre.y));
            instance.transform.position += foot - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return instance;
        }

        public static Bounds BoundsOf(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            if (renderers.Length == 0) throw new InvalidOperationException("Landmark has no rendered geometry: " + instance.name);
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        // Matches the existing desert island surface; no new terrain is generated by this helper.
        public static float GroundHeight(float x, float z)
        {
            float edge = 1 - Smooth(.75f, 1.08f, Mathf.Sqrt(x * x / 225 + z * z / 169));
            float waves = Mathf.Pow(.5f + .5f * Mathf.Sin(x * .32f + z * .21f + .7f), 1.5f) * 2.15f;
            float duneBack = Mathf.Exp(-((x + 3) * (x + 3) / 70 + (z - 7) * (z - 7) / 16)) * 2.2f;
            float oasis = Mathf.Exp(-((x + 4.7f) * (x + 4.7f) / 8 + (z + 3.8f) * (z + 3.8f) / 13));
            return Mathf.Lerp(-1.25f + edge * (2 + waves + duneBack), .30f, Smooth(.18f, .55f, oasis));
        }

        private static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

        private static T RequireAsset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path)
            ?? throw new InvalidOperationException("Import the 182 landmark asset before composing the map: " + path);
    }
}
