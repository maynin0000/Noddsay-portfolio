using System.Linq;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Noddsay.Editor
{
    public static class BoostCameraEffectSetup
    {
        public const string MaterialPath = RiverBoostSetup.Folder + "/BoostSpeedLines.mat";

        [MenuItem("noddsay/Sandbox/River Boosts/Install Camera Feedback")]
        public static void Install()
        {
            var settings = RiverBoostSetup.GetSettings();
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                var shader = Shader.Find("Noddsay/Gameplay/Boost Speed Lines");
                if (shader == null || ShaderUtil.ShaderHasError(shader)) throw new System.InvalidOperationException("Boost speed lines shader must compile first.");
                material = new Material(shader) { name = "BoostSpeedLines" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
            {
                var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid));
                var feature = renderer.rendererFeatures.OfType<BoostSpeedLinesFeature>().FirstOrDefault();
                if (feature == null)
                {
                    feature = ScriptableObject.CreateInstance<BoostSpeedLinesFeature>();
                    feature.name = "Boost Speed Lines";
                    feature.hideFlags = HideFlags.HideInHierarchy;
                    AssetDatabase.AddObjectToAsset(feature, renderer);
                    renderer.rendererFeatures.Add(feature);
                    // Keep Unity's serialized feature ID map consistent, as the Renderer inspector does.
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long id);
                    var serialized = new SerializedObject(renderer);
                    var map = serialized.FindProperty("m_RendererFeatureMap");
                    map.arraySize = renderer.rendererFeatures.Count;
                    map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                feature.EffectMaterial = material;
                feature.SetActive(true);
                feature.Create();
                renderer.SetDirty();
                EditorUtility.SetDirty(feature);
                EditorUtility.SetDirty(renderer);
            }
            foreach (var follow in Object.FindObjectsByType<BoatFollowCamera>())
            {
                if (follow.Target == null || !follow.Target.TryGetComponent(out KeyboardRowingBoat boat)) continue;
                var effect = follow.GetComponent<BoostCameraEffect>();
                if (effect == null) effect = Undo.AddComponent<BoostCameraEffect>(follow.gameObject);
                Undo.RecordObject(effect, "Bind team-local boost feedback");
                effect.Configure(boat, settings);
                EditorUtility.SetDirty(effect);
                if (PrefabUtility.IsPartOfPrefabInstance(effect)) PrefabUtility.RecordPrefabInstancePropertyModifications(effect);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
