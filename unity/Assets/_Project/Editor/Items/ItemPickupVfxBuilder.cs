using System.IO;
using Noddsay.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    public static class ItemPickupVfxBuilder
    {
        public const string PrefabPath = "Assets/_Project/Prefabs/Items/Effects/ItemBoxBreakBurst.prefab";
        private const string ArtFolder = "Assets/_Project/Art/Models/Items/Effects";

        public static void BindPickupEffect()
        {
            Material("Pickup_GlassShard", new Color(.12f, .76f, .9f, .76f), .24f);
            Material("Pickup_GoldChip", new Color(1f, .65f, .1f, 1f), .45f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var effect = prefab ? prefab.GetComponent<ItemBoxBreakBurst>() : null;
            if (!effect) effect = Build();
            string path = ItemAssetBuilder.PrefabFolder + "/MysteryItemBox.prefab";
            var box = PrefabUtility.LoadPrefabContents(path);
            try
            {
                box.GetComponent<ItemPickupBox>().ConfigureBreakEffect(effect);
                PrefabUtility.SaveAsPrefabAsset(box, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(box); }
        }

        private static ItemBoxBreakBurst Build()
        {
            Directory.CreateDirectory(ArtFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            AssetDatabase.Refresh();
            var root = new GameObject("ItemBoxBreakBurst", typeof(ItemBoxBreakBurst));
            try
            {
                var glass = Material("Pickup_GlassShard", new Color(.12f, .76f, .9f, .76f), .24f);
                var gold = Material("Pickup_GoldChip", new Color(1f, .65f, .1f, 1f), .45f);
                AddBurst(root.transform, "Aqua glass panels", ShardMesh("GlassShard", .08f), glass, 16, .17f, .28f);
                AddBurst(root.transform, "Gold frame chips", ShardMesh("GoldChip", .28f), gold, 6, .07f, .13f);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<ItemBoxBreakBurst>();
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static Material Material(string name, Color tint, float metallic)
        {
            string path = ItemAssetBuilder.MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
            material.SetColor("_BaseColor", tint);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", .5f);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_Cull", (float)CullMode.Back);
            UnityEditor.BaseShaderGUI.SetupMaterialBlendMode(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Mesh ShardMesh(string name, float depth)
        {
            string path = ArtFolder + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh) return mesh;
            mesh = new Mesh { name = name };
            // A triangular prism reads as a panel fragment, with thickness as it turns.
            mesh.vertices = new[] {
                new Vector3(-.55f,-.45f,-depth), new Vector3(.55f,-.3f,-depth), new Vector3(.12f,.55f,-depth),
                new Vector3(-.55f,-.45f,depth), new Vector3(.55f,-.3f,depth), new Vector3(.12f,.55f,depth) };
            mesh.triangles = new[] { 2,1,0, 3,4,5, 0,1,4, 0,4,3, 1,2,5, 1,5,4, 2,0,3, 2,3,5 };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void AddBurst(Transform parent, string name, Mesh mesh, Material material, int count, float minSize, float maxSize)
        {
            var go = new GameObject(name, typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f; main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.65f, 1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = .25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count;
            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = .55f; shape.radiusThickness = 0f;
            var rotation = ps.rotationOverLifetime;
            rotation.enabled = true; rotation.separateAxes = true;
            rotation.x = new ParticleSystem.MinMaxCurve(-5f, 5f);
            rotation.y = new ParticleSystem.MinMaxCurve(-4f, 4f);
            rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .4f), new GradientAlphaKey(0, 1) });
            fade.color = gradient;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(.6f, .85f), new Keyframe(1, .2f)));
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh; renderer.mesh = mesh;
            renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
