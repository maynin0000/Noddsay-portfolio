using System;
using System.IO;
using System.Linq;
using System.Text;
using Noddsay.Gameplay;
using Noddsay.Motion;
using Noddsay.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Explicit asset preparation. Existing authored rower prefabs are never regenerated.</summary>
    public static class RowerCatalogBuilder
    {
        public const string SettingsPath = "Assets/_Project/Settings/VisionRace.asset";
        public const string CatalogPath = "Assets/_Project/Settings/RowerCharacters.asset";
        private const string Prefabs = "Assets/_Project/Prefabs/Characters";
        private const string Rigs = "Assets/_Project/Prefabs/Motion";

        [MenuItem("noddsay/Characters/Prepare Eight Rower Characters")]
        public static void Prepare()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            Directory.CreateDirectory("Assets/_Project/Settings");
            Directory.CreateDirectory(Rigs);
            AssetDatabase.Refresh();
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(SaveCurrentCharacterPair.BoatPrefab);
            if (!template) throw new InvalidOperationException("Save the authored character raft first.");
            var entries = new RowerCharacterCatalog.Entry[8];
            var report = new StringBuilder();
            for (int i = 1; i <= 8; i++)
            {
                string name = "Char" + i.ToString("00");
                string folder = "Assets/_Project/Art/Characters/3DCharacter/" + name;
                string modelPath = folder + "/" + name + "_fixed.fbx";
                var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
                if (importer == null) throw new InvalidOperationException("Missing " + modelPath);
                if (importer.animationType != ModelImporterAnimationType.Human || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.importAnimation = false;
                    importer.SaveAndReimport();
                }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                var avatar = model.GetComponent<Animator>();
                if (!avatar || !avatar.isHuman || !avatar.avatar || !avatar.avatar.isValid)
                    throw new InvalidOperationException(name + " has no valid Humanoid avatar.");
                string prefabPath = Prefabs + "/" + name + "Rower.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (!prefab)
                {
                    Material material = PrepareMaterial(folder, name);
                    prefab = FitCharacter(template, model, material, prefabPath);
                }
                ValidatePrefab(prefab);
                entries[i - 1] = new RowerCharacterCatalog.Entry { id = "char-" + i.ToString("00"), prefab = prefab };
                report.AppendLine(name + ": Humanoid valid, URP material, sitting controller, reusable prefab");
            }
            var catalog = LoadOrCreate<RowerCharacterCatalog>(CatalogPath);
            catalog.Configure(entries);
            EditorUtility.SetDirty(catalog);
            var settings = LoadOrCreate<VisionRaceSettings>(SettingsPath);
            if (settings.teams == null || settings.teams.Length != VisionPlayerState.TeamCount)
            {
                settings.teams = new RaceTeamDefinition[VisionPlayerState.TeamCount];
                for (int team = 0; team < settings.teams.Length; team++)
                    settings.teams[team] = LoadOrCreate<RaceTeamDefinition>("Assets/_Project/Settings/RaceTeam" + (team + 1) + ".asset");
            }
            settings.characters = catalog;
            if (!settings.boatPrefab || AssetDatabase.GetAssetPath(settings.boatPrefab) == SaveCurrentCharacterPair.BoatPrefab)
                settings.boatPrefab = PrepareBoatRig(template, entries);
            if (!settings.cameraPrefab) settings.cameraPrefab = PrepareCameraRig();
            settings.inputPrefab = PrepareInputRig();
            var inputContents = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(settings.inputPrefab));
            try
            {
                inputContents.GetComponent<VisionTeamBoatDriver>().SetTeamDefinitions(settings.teams);
                PrefabUtility.SaveAsPrefabAsset(inputContents, AssetDatabase.GetAssetPath(settings.inputPrefab));
            }
            finally { PrefabUtility.UnloadPrefabContents(inputContents); }
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Artifacts/Vision179");
            File.WriteAllText("Artifacts/Vision179/characters.txt", report.ToString());
            Debug.Log("ROWER_CATALOG_READY: " + CatalogPath);
        }

        public static void ValidatePrefab(GameObject prefab)
        {
            var animator = prefab ? prefab.GetComponent<Animator>() : null;
            if (!animator || !animator.isHuman || !animator.avatar || !animator.avatar.isValid || !animator.runtimeAnimatorController)
                throw new InvalidOperationException("Invalid rower animator: " + prefab);
            if (!prefab.GetComponent<RowerCharacterPose>()) throw new InvalidOperationException("Missing seated profile: " + prefab);
            var skins = prefab.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (skins.Length == 0) throw new InvalidOperationException("Missing character mesh: " + prefab);
            foreach (var skin in skins)
                foreach (var material in skin.sharedMaterials)
                    if (!material || !material.shader || material.shader.name == "Hidden/InternalErrorShader" || !material.GetTexture("_BaseMap"))
                        throw new InvalidOperationException("Missing character material/texture: " + prefab);
        }

        private static GameObject FitCharacter(GameObject template, GameObject model, Material material, string path)
        {
            var raft = Object.Instantiate(template);
            try
            {
                raft.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rider = raft.GetComponentsInChildren<RaftRider>().Single(r => r.Side == KeyboardRowingBoat.OarSide.Left);
                var previous = rider.GetComponentInChildren<Animator>();
                Vector3 hip = previous.GetBoneTransform(HumanBodyBones.Hips).position;
                var controller = previous.runtimeAnimatorController;
                var figure = (GameObject)PrefabUtility.InstantiatePrefab(model, rider.transform);
                figure.name = model.name;
                var animator = figure.GetComponent<Animator>();
                float standingHeight = CharacterSeatInspection.Measure(animator, rider.transform).size.y;
                if (standingHeight <= .01f) throw new InvalidOperationException("No measurable character mesh: " + model);
                figure.transform.localScale *= 2.85f / standingHeight;
                foreach (var skin in figure.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.sharedMaterials = Enumerable.Repeat(material, skin.sharedMaterials.Length).ToArray();
                    skin.updateWhenOffscreen = true;
                }
                Object.DestroyImmediate(previous.gameObject);
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var profile = figure.AddComponent<RowerCharacterPose>();
                profile.Configure(true, 1, Vector2.zero);
                rider.PreviewPaddleGrip();
                figure.transform.position += hip - animator.GetBoneTransform(HumanBodyBones.Hips).position;
                rider.PreviewPaddleGrip();
                float deck = rider.transform.localPosition.y - .08f;
                var angles = Vector2.zero;
                for (int pass = 0; pass < 3; pass++)
                {
                    for (int leg = 0; leg < 2; leg++)
                    {
                        var footType = leg == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot;
                        var hipType = leg == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
                        float clearance = CharacterSeatInspection.Measure(animator, raft.transform, footType).min.y - deck - .025f;
                        float length = Vector3.Distance(animator.GetBoneTransform(hipType).position, animator.GetBoneTransform(footType).position);
                        angles[leg] += Mathf.Asin(Mathf.Clamp(clearance / Mathf.Max(.01f, length), -.3f, .3f)) * Mathf.Rad2Deg;
                    }
                    rider.ConfigureLegFloorCorrection(angles);
                }
                if (!rider.HasPaddleGrip) throw new InvalidOperationException("Could not bind paddle: " + model);
                foreach (var component in figure.GetComponentsInChildren<Component>(true))
                    if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                return PrefabUtility.SaveAsPrefabAsset(figure, path);
            }
            finally { Object.DestroyImmediate(raft); }
        }

        private static Material PrepareMaterial(string folder, string name)
        {
            string textures = folder + "/Textures";
            var colors = Directory.GetFiles(textures).Where(p => !p.EndsWith(".meta") &&
                (Path.GetFileName(p).IndexOf("BaseColor", StringComparison.OrdinalIgnoreCase) >= 0 || Path.GetFileName(p).Equals("Color.jpg", StringComparison.OrdinalIgnoreCase))).ToArray();
            if (colors.Length != 1) throw new InvalidOperationException("Expected one base color for " + name);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("URP/Lit is unavailable.");
            var material = new Material(shader) { name = name + "_URP" };
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(colors[0].Replace('\\', '/')));
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Smoothness", .25f);
            string normal = textures + "/Normal.png";
            if (AssetImporter.GetAtPath(normal) is TextureImporter importer)
            {
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; importer.SaveAndReimport(); }
                material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                material.EnableKeyword("_NORMALMAP");
            }
            string path = folder + "/" + name + "_URP.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing) { Object.DestroyImmediate(material); return existing; }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static GameObject PrepareCameraRig()
        {
            var root = new GameObject("TeamBoatCamera", typeof(Camera), typeof(BoatFollowCamera));
            try
            {
                var source = Camera.main;
                if (source != null)
                {
                    root.GetComponent<Camera>().CopyFrom(source);
                    // Keep URP rendering settings without copying gameplay HUDs or an AudioListener.
                    foreach (var component in source.GetComponents<MonoBehaviour>())
                        if (component != null && component.GetType().FullName == "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData")
                            EditorUtility.CopySerialized(component, root.AddComponent(component.GetType()));
                }
                else root.GetComponent<Camera>().fieldOfView = 60;
                root.GetComponent<Camera>().rect = new Rect(0, 0, 1, 1);
                return PrefabUtility.SaveAsPrefabAsset(root, Rigs + "/TeamBoatCamera.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject PrepareInputRig()
        {
            string path = Rigs + "/VisionInputRig.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing)
            {
                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    contents.GetComponent<FakeMotionSource>().KeyboardBindings = MotionKeyboardBindingsAsset.Load();
                    var passage = contents.GetComponent<VisionLowLogPassage>();
                    if (!passage) passage = contents.AddComponent<VisionLowLogPassage>();
                    passage.Driver = contents.GetComponent<VisionTeamBoatDriver>();
                    PrefabUtility.SaveAsPrefabAsset(contents, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(contents); }
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            var root = new GameObject("VisionInputRig");
            try
            {
                var router = root.AddComponent<VisionInputRouter>();
                var fake = root.AddComponent<FakeMotionSource>();
                fake.KeyboardBindings = MotionKeyboardBindingsAsset.Load();
                router.MotionSourceComponent = fake;
                var feed = root.AddComponent<VisionCameraFeed>();
                var driver = root.AddComponent<VisionTeamBoatDriver>();
                driver.Router = router;
                root.AddComponent<VisionLowLogPassage>().Driver = driver;
                var hud = root.AddComponent<VisionInputHud>();
                hud.Router = router; hud.Feed = feed; hud.Driver = driver;
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject PrepareBoatRig(GameObject template, RowerCharacterCatalog.Entry[] entries)
        {
            string path = Rigs + "/VisionRaft.prefab";
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing) return existing;
            var root = (GameObject)PrefabUtility.InstantiatePrefab(template);
            try
            {
                var crew = root.AddComponent<RaftCrew>();
                foreach (var seat in root.GetComponentsInChildren<RaftRider>())
                {
                    int side = (int)seat.Side;
                    crew.BindSeat(side, seat, entries[side].prefab, seat.GetComponentInChildren<Animator>().gameObject);
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
