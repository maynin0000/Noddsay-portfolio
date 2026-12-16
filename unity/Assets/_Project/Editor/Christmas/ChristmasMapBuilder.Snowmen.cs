using System;
using System.IO;
using Noddsay.Christmas;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static partial class ChristmasMapBuilder
    {
        private const string SnowmanTemplatesName = "Snowman throw templates | copied at run time";

        /// <summary>
        /// Readies <see cref="ChristmasSnowmanThrows"/> on the race rig: an inactive snowman and snowball to copy for every
        /// throw, and the transparent snow splat shown over a team camera when the snowball hits.
        /// </summary>
        [MenuItem("noddsay/Christmas/8 Snowman throws")]
        public static void InstallSnowmanThrows()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path != ScenePath)
                throw new InvalidOperationException("Stop Play and open " + ScenePath + " as the active scene.");
            var driver = Object.FindAnyObjectByType<VisionTeamBoatDriver>() ?? throw new InvalidOperationException("No race rig in the scene.");
            // Re-created each run so tuning always comes from the script's defaults, not values saved in the scene earlier.
            var stale = driver.GetComponent<ChristmasSnowmanThrows>();
            if (stale) Object.DestroyImmediate(stale);
            var throws = driver.gameObject.AddComponent<ChristmasSnowmanThrows>();
            var old = driver.transform.Find(SnowmanTemplatesName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var templates = new GameObject(SnowmanTemplatesName).transform;
            templates.SetParent(driver.transform, false);
            templates.position = new Vector3(0f, -50f, 0f); // out of sight even if switched on by mistake

            propScale = 1f;
            // The snowman's pivot sits at its feet and it faces +Z, so a copy can be turned straight to the sled.
            var snowman = new GameObject("Snowman thrower").transform;
            snowman.SetParent(templates, false);
            Place(snowman, Happy, "Snowman_001", snowman.position, 3.4f, SnowmanModelYaw, baseY: snowman.position.y); // centred on the pivot, feet on it
            snowman.gameObject.SetActive(false);

            var ball = new GameObject("Thrown snowball").transform;
            ball.SetParent(templates, false);
            var lump = Place(ball, Happy, "Snow_002", ball.position, .8f, 0f, baseY: ball.position.y);
            lump.transform.position += ball.position - RenderBounds(lump).center;
            ball.gameObject.SetActive(false);

            foreach (var collider in templates.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            foreach (var renderer in templates.GetComponentsInChildren<Renderer>(true)) GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, 0);

            var data = new SerializedObject(throws);
            data.FindProperty("driver").objectReferenceValue = driver;
            data.FindProperty("snowmanTemplate").objectReferenceValue = snowman.gameObject;
            data.FindProperty("ballTemplate").objectReferenceValue = ball.gameObject;
            data.FindProperty("splatMaterial").objectReferenceValue = SnowSplatMaterial();
            data.FindProperty("burstMaterial").objectReferenceValue = SnowflakeMaterial(); // soft white dot, the falling snow's
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            Debug.Log("CHRISTMAS_SNOWMAN_THROWS ready on " + driver.name);
        }

        /// <summary>Turns the ithappy snowman model to face +Z (its face side).</summary>
        private const float SnowmanModelYaw = 0f;

        private static Material SnowSplatMaterial()
        {
            string texturePath = Art + "/Snow splat.png", path = Art + "/Snow splat.mat";
            if (!File.Exists(texturePath))
            {
                const int size = 256;
                var splat = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var random = new System.Random(1225);
                // A few big soft lumps near the edges and corners, a clear middle so the course stays readable.
                var blobs = new (Vector2 at, float r)[22];
                for (int i = 0; i < blobs.Length; i++)
                {
                    float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                    float reach = .55f + (float)random.NextDouble() * .5f;
                    blobs[i] = (new Vector2(.5f + Mathf.Cos(angle) * reach * .5f, .5f + Mathf.Sin(angle) * reach * .5f), .06f + (float)random.NextDouble() * .13f);
                }
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        var p = new Vector2((x + .5f) / size, (y + .5f) / size);
                        float a = 0f;
                        foreach (var (at, r) in blobs) a = Mathf.Max(a, Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(r * .6f, r, Vector2.Distance(p, at))));
                        float shade = .9f + .1f * Mathf.PerlinNoise(x * .08f, y * .08f);
                        splat.SetPixel(x, y, new Color(shade, shade, 1f, a * .95f));
                    }
                File.WriteAllBytes(texturePath, splat.EncodeToPNG());
                Object.DestroyImmediate(splat);
                AssetDatabase.ImportAsset(texturePath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Snow splat" };
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
                material.SetColor("_BaseColor", Color.white);
                Transparent(material, false);
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay;
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }
    }
}
