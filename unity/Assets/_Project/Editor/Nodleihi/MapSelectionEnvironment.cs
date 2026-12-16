using System;
using System.IO;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Updates only the preview environment, preserving hand-placed island art.</summary>
    public static class MapSelectionEnvironment
    {
        private const string Art = "Assets/_Project/Art/UI/MapSelection/WorldV2";
        private const string World = "Assets/_Project/Prefabs/UI/Nodleihi/MapSelectionWorld.prefab";

        [MenuItem("noddsay/Map Selection/Refresh Sky and Sea (preserve islands)")]
        public static void RefreshPrefab()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before updating the preview prefab.");
            var root = PrefabUtility.LoadPrefabContents(World);
            try
            {
                Apply(root.GetComponent<MapDioramaRig>());
                MapSelectionCoastRefinement.Apply(root.GetComponent<MapDioramaRig>());
                PrefabUtility.SaveAsPrefabAsset(root, World);
                AssetDatabase.SaveAssets();
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void Apply(MapDioramaRig rig)
        {
            Directory.CreateDirectory(Art + "/Materials");
            Directory.CreateDirectory(Art + "/Meshes");
            var dome = rig.transform.Find("Local sky dome • no global sky settings");
            if (dome) UnityEngine.Object.DestroyImmediate(dome.gameObject);

            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/AllSkyFree/Epic_BlueSunset/Epic_BlueSunset Equirect.mat");
            if (!source) throw new InvalidOperationException("AllSkyFree Blue Sunset source is missing.");
            var sky = new Material(Shader.Find("Noddsay/MapSelection/Local Cubemap Sky")) { name = "Archipelago daylight sky" };
            sky.SetTexture("_Tex", source.GetTexture("_Tex"));
            sky.SetColor("_Tint", new Color(.5f, .52f, .54f));
            sky.SetFloat("_Exposure", 1.22f); sky.SetFloat("_Rotation", 35);
            // A curved ocean reveals sky below the ordinary cube equator. Align the horizon without
            // showing the source panorama's mirrored lower hemisphere above the water.
            sky.SetFloat("_HorizonLift", .18f);
            var camera = rig.lens;
            var skybox = camera.GetComponent<Skybox>();
            if (!skybox) skybox = camera.gameObject.AddComponent<Skybox>();
            skybox.material = Save(sky, Art + "/Materials/Archipelago daylight sky.mat");
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.farClipPlane = 2200;

            // A shallow spherical cap gives the archipelago a gently rounded horizon.
            // Its outer edges are below the visible tangent, so no square plane edge shows.
            var ocean = rig.transform.Find("Horizon ocean");
            if (!ocean) throw new InvalidOperationException("Preview ocean is missing.");
            const int steps = 160;
            const float radius = 3500;
            var mesh = new Mesh { name = "Horizon ocean" };
            var vertices = new Vector3[(steps + 1) * (steps + 1)];
            var indices = new int[steps * steps * 6];
            for (int z = 0; z <= steps; z++)
            for (int x = 0; x <= steps; x++)
            {
                float px = Mathf.Lerp(-1000, 1000, x / (float)steps);
                float pz = Mathf.Lerp(-1000, 1000, z / (float)steps);
                float distance = Mathf.Sqrt(px * px + pz * pz);
                float curvature = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(50, 130, distance));
                float height = (Mathf.Sqrt(radius * radius - px * px - pz * pz) - radius) * curvature - .22f;
                vertices[z * (steps + 1) + x] = new Vector3(px, height, pz);
                if (x == steps || z == steps) continue;
                int i = z * (steps + 1) + x, t = (z * steps + x) * 6;
                indices[t] = i; indices[t + 1] = i + steps + 1; indices[t + 2] = i + 1;
                indices[t + 3] = i + 1; indices[t + 4] = i + steps + 1; indices[t + 5] = i + steps + 2;
            }
            mesh.vertices = vertices; mesh.triangles = indices; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            ocean.GetComponent<MeshFilter>().sharedMesh = Save(mesh, Art + "/Meshes/Horizon ocean.asset");
            var sea = new Material(Shader.Find("Noddsay/MapSelection/Quiet Sea")) { name = "Ocean" };
            sea.SetColor("_Deep", new Color(.045f, .40f, .55f));
            sea.SetColor("_Shallow", new Color(.055f, .64f, .64f));
            sea.SetColor("_Horizon", new Color(.15f, .49f, .63f));
            sea.SetTexture("_CloudsTex", skybox.material.GetTexture("_Tex"));
            var renderer = ocean.GetComponent<Renderer>();
            renderer.sharedMaterial = Save(sea, Art + "/Materials/Ocean.mat");
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;

            SetPose(rig.overview, new Vector3(-7, 29, -50), new Vector3(-6, 1, 8));
            // Lower and closer viewpoints place the landmarks above the full-size details panel.
            SetPose(rig.closeups[0], new Vector3(-15, 9.5f, -26), new Vector3(-17, 2.8f, 6));
            SetPose(rig.closeups[1], new Vector3(31, 10, -19), new Vector3(12, 2.8f, 15));
            camera.transform.SetPositionAndRotation(rig.overview.position, rig.overview.rotation);
            MapSelectionLighting.Apply(rig);
        }

        private static void SetPose(Transform pose, Vector3 position, Vector3 aim)
        {
            pose.localPosition = position;
            pose.localRotation = Quaternion.LookRotation(aim - position);
        }

        private static T Save<T>(T value, string path) where T : UnityEngine.Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!existing) { AssetDatabase.CreateAsset(value, path); return value; }
            // CopySerialized alone leaves an existing Mesh's GPU buffers stale until reload.
            if (existing is Mesh targetMesh && value is Mesh sourceMesh)
            {
                targetMesh.Clear(); targetMesh.indexFormat = sourceMesh.indexFormat;
                targetMesh.vertices = sourceMesh.vertices; targetMesh.triangles = sourceMesh.triangles;
                targetMesh.normals = sourceMesh.normals; targetMesh.bounds = sourceMesh.bounds;
                targetMesh.name = sourceMesh.name;
            }
            else EditorUtility.CopySerialized(value, existing);
            EditorUtility.SetDirty(existing);
            UnityEngine.Object.DestroyImmediate(value); return existing;
        }
    }
}
