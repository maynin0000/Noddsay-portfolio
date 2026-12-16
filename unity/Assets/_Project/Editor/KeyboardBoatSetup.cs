using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Noddsay.Gameplay;
using Noddsay.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Noddsay.Editor
{
    /// <summary>Adds the keyboard raft without regenerating the river or changing its sky and lighting.</summary>
    public static class KeyboardBoatSetup
    {
        public const string PrefabPath = "Assets/_Project/Prefabs/Boats/KeyboardRaft.prefab";
        /// <summary>
        /// Source raft model ("Low Poly Boats and Raft" by PixelDevZ). Swap this path to use another pack;
        /// scale, water line, seats, oars and the hull are measured from the model's log slab.
        /// </summary>
        public const string RaftSourcePrefab = "Assets/Low Poly Boats & Raft/Low Poly Raft/Low Poly Prefab/Low Poly Raft.prefab";
        /// <summary>URP copies of the pack's Built-in Standard materials are written here.</summary>
        private const string MaterialFolder = "Assets/_Project/Art/Materials/Boats";
        /// <summary>Length of the log deck along the raft's forward axis; width follows the same planar scale.</summary>
        private const float DeckLength = 5.6f;
        /// <summary>Logs are not thickened beyond this factor, so a stretched deck keeps a low profile.</summary>
        private const float MaximumThicknessScale = 1.5f;
        /// <summary>How deep the log bottoms sit under the water line (the boat floats 3 cm above the surface).</summary>
        private const float LogDraft = 0.15f;
        /// <summary>Nothing on the raft may reach the low-log clearance (1.15 m above the water): masts and sails are hidden.</summary>
        private const float MaximumHeight = 1.1f;
        private const float SeatSpacing = 1.6f;
        /// <summary>
        /// Rower figures ("Free Pack - Stick Man" by PolyOne Studio, humanoid rig with a URP material). The first
        /// prefab under this folder whose name contains <see cref="RiderPrefabHint"/> (or the first prefab at
        /// all) sits on each seat, scaled so it would stand <see cref="RiderHeight"/> tall. Without the folder
        /// the raft is built without figures.
        /// </summary>
        public const string RiderSourceFolder = "Assets/PolyOne/Free Stickman/Prefabs";
        public const string RiderPrefabHint = "Stick Man";
        /// <summary>The pack's sitting clip, sampled into the prefab so the figures sit in the editor too; RaftRider plays it at runtime.</summary>
        public const string RiderPoseClip = "Assets/PolyOne/Free Stickman/Animation/Sitting.anim";
        /// <summary>Normalized time of the sampled pose (1 = the clip's last frame).</summary>
        private const float RiderPoseTime = 1f;
        /// <summary>Standing height of a figure (larger than life so it reads at the chase-camera distance); sat straight on the 0.45 m deck, its head still reaches the 1.55-2.35 m head trigger.</summary>
        private const float RiderHeight = 2.85f;
        /// <summary>Yaw applied to the figure so it faces the bow (+Z); change if the pack's model faces another way.</summary>
        private const float RiderYaw = 0f;

        [MenuItem("noddsay/Sandbox/Setup Keyboard Raft")]
        public static void Setup()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before setting up the raft.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open the Stage01_River scene first.");
            var vision = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<VisionTeamBoatDriver>()).FirstOrDefault();
            if (vision != null)
            {
                VisionRaceSetup.SetupRiverSandbox();
                return;
            }
            var boat = Object.FindAnyObjectByType<KeyboardRowingBoat>();
            if (boat == null)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) CreatePrefab();
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
                Undo.RegisterCreatedObjectUndo(instance, "Add keyboard raft");
                instance.name = "Keyboard Raft | A left oar | D right oar | R restart";
                instance.transform.SetPositionAndRotation(TropicalRiverCourse.CenterAtDistance(7f) + Vector3.up * 0.03f,
                    Quaternion.LookRotation(TropicalRiverCourse.Tangent(TropicalRiverCourse.ParameterAtDistance(7f))));
                boat = instance.GetComponent<KeyboardRowingBoat>();
            }
            Camera camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("The river scene needs its MainCamera.");
            Undo.RecordObject(camera.gameObject, "Name boat camera");
            camera.gameObject.name = "Boat Camera | follows Keyboard Raft";
            var tour = camera.GetComponent<TropicalRiverPreview>();
            if (tour != null) { Undo.RecordObject(tour, "Switch from camera tour to rowing"); tour.enabled = false; }
            var follow = camera.GetComponent<BoatFollowCamera>();
            if (follow == null) follow = Undo.AddComponent<BoatFollowCamera>(camera.gameObject);
            Undo.RecordObject(follow, "Follow keyboard raft");
            follow.Target = boat.transform;
            follow.enabled = true;
            Undo.RecordObject(camera.transform, "Frame keyboard raft");
            Physics.SyncTransforms();
            follow.Snap();
            var hud = camera.GetComponent<RowingPrototypeHud>();
            if (hud == null) hud = Undo.AddComponent<RowingPrototypeHud>(camera.gameObject);
            Undo.RecordObject(hud, "Connect rowing HUD");
            hud.Boat = boat;
            hud.enabled = true;
            ItemRaceSetup.EnsureBoatBindings(boat, camera);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = boat.gameObject;
            EditorGUIUtility.PingObject(boat.gameObject);
            Debug.Log("KEYBOARD_RAFT_READY: Play, tap A/D to row, R to restart. " + PrefabPath);
        }

        /// <summary>Updates the prefab in place, preserving its GUID and existing scene instance references.</summary>
        [MenuItem("noddsay/Sandbox/Rebuild Keyboard Raft Prefab")]
        public static void Rebuild()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before rebuilding the raft.");
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open the Stage01_River scene first.");
            // SaveAsPrefabAsset overwrites the existing asset without replacing its .meta file.
            // Build successfully before touching the scene; a missing source must not delete its boat.
            CreatePrefab();
            Setup();
        }

        private static void CreatePrefab()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var root = new GameObject("KeyboardRaft");
            try
            {
                var body = root.AddComponent<Rigidbody>();
                body.mass = 180f;
                body.useGravity = true;
                body.linearDamping = 0.02f;
                body.angularDamping = 0.05f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                GameObject raft = AddVisual(RaftSourcePrefab, root.transform);
                HidePackPaddles(raft);
                List<Renderer> slab = FitRaft(raft);
                ConvertMaterials(raft);
                Bounds deck = DeckBounds(slab, out float deckTop);
                // The dynamic raft collides with its log slab only; the hull box stays just inside the deck edges.
                var hull = root.AddComponent<BoxCollider>();
                hull.center = new Vector3(deck.center.x, deckTop * 0.5f, deck.center.z);
                hull.size = new Vector3(deck.size.x - 0.2f, Mathf.Max(0.6f, deckTop), deck.size.z - 0.2f);
                // Rowers sit on the deck 1.6 m apart; each oar pivots beside its rower's hands and crosses the deck edge.
                float seatHeight = deckTop + 0.45f;
                AddSeat(root.transform, "LeftSeat", -SeatSpacing * 0.5f, seatHeight);
                AddSeat(root.transform, "RightSeat", SeatSpacing * 0.5f, seatHeight);
                float oarX = SeatSpacing * 0.5f + 0.45f;
                Transform left = AddOar(root.transform, -1, oarX, deckTop + 0.55f);
                Transform right = AddOar(root.transform, 1, oarX, deckTop + 0.55f);
                var controller = root.AddComponent<KeyboardRowingBoat>();
                root.AddComponent<ItemInventory>();
                string riderPrefab = FindRiderPrefab();
                if (riderPrefab != null)
                {
                    AddRider(root.transform, raft, controller, KeyboardRowingBoat.OarSide.Left, riderPrefab, -SeatSpacing * 0.5f, deckTop);
                    AddRider(root.transform, raft, controller, KeyboardRowingBoat.OarSide.Right, riderPrefab, SeatSpacing * 0.5f, deckTop);
                }
                else Debug.LogWarning("KEYBOARD_RAFT_RIDERS: no prefab under " + RiderSourceFolder + "; the raft has no rower figures.");
                var serialized = new SerializedObject(controller);
                serialized.FindProperty("leftOar").objectReferenceValue = left;
                serialized.FindProperty("rightOar").objectReferenceValue = right;
                // Both rowers' heads, 1.05 m above the seats as on the canoe; the low-log trigger spans 1.15-2.65 m.
                serialized.FindProperty("rowerHeadCenter").vector3Value = new Vector3(0f, seatHeight + 1.05f, -0.65f);
                serialized.FindProperty("rowerHeadSize").vector3Value = new Vector3(SeatSpacing + 1.2f, 0.8f, 1.4f);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                foreach (var rider in root.GetComponentsInChildren<RaftRider>()) rider.PreviewPaddleGrip();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"KEYBOARD_RAFT_PREFAB: {RaftSourcePrefab} scale {raft.transform.localScale:F2} offset {raft.transform.localPosition:F2}, deck {deck.size.x:F2} x {deck.size.z:F2} m, deck top {deckTop:F2} m, hull {hull.size:F2}, seats x=+-{SeatSpacing * 0.5f} y={seatHeight:F2}");
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static string FindRiderPrefab()
        {
            if (!AssetDatabase.IsValidFolder(RiderSourceFolder)) return null;
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { RiderSourceFolder }))
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(StringComparer.Ordinal);
            if (RiderPrefabHint.Length > 0)
            {
                string hinted = paths.Find(path => Path.GetFileNameWithoutExtension(path).IndexOf(RiderPrefabHint, StringComparison.OrdinalIgnoreCase) >= 0);
                if (hinted != null) return hinted;
            }
            return paths.Count > 0 ? paths[0] : null;
        }

        /// <summary>The deck sits this far under the hip joint of the seated figure.</summary>
        private const float HipAboveSeat = 0.08f;
        private const float SeatZ = -0.65f;

        /// <summary>
        /// Seats a figure: scaled so it would stand <see cref="RiderHeight"/> tall, posed with the sitting clip,
        /// centred on the seat and facing the bow, with its hips straight on the deck (no seat: the lower legs
        /// disappear into the log slab). The pivot carrying <see cref="RaftRider"/> is at the hips, so ducking
        /// bows the figure forward.
        /// </summary>
        private static void AddRider(Transform parent, GameObject raft, KeyboardRowingBoat boat, KeyboardRowingBoat.OarSide side, string prefab, float x, float deckTop)
        {
            string label = side == KeyboardRowingBoat.OarSide.Left ? "Left" : "Right";
            var pivot = new GameObject(label + " rower").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = new Vector3(x, deckTop, SeatZ);
            pivot.localRotation = Quaternion.Euler(0f, RiderYaw, 0f);
            GameObject figure = AddVisual(prefab, pivot);
            ConvertMaterials(figure);
            var skins = figure.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if (skins.Length == 0) throw new InvalidOperationException("Rider prefab has no skinned mesh: " + prefab);
            // Scale from the standing (bind) height, then sample the seated pose.
            Bounds raw = SkinnedBounds(skins);
            float scale = RiderHeight / Mathf.Max(0.01f, raw.size.y);
            figure.transform.localScale = Vector3.one * scale;
            var animator = figure.GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(RiderPoseClip);
            if (clip != null) clip.SampleAnimation(figure, clip.length * RiderPoseTime);
            else Debug.LogWarning("KEYBOARD_RAFT_RIDER: pose clip missing: " + RiderPoseClip);
            Bounds posed = SkinnedBounds(skins);
            // Feet on the deck, figure centred on the seat (world space equals raft space while the root is at the origin).
            figure.transform.position += pivot.position - new Vector3(posed.center.x, posed.min.y, posed.center.z);
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            float seatTop = deckTop;
            if (hips != null)
            {
                // Drop the whole figure until its hips rest on the deck, then pivot it there.
                Vector3 hipPosition = hips.position;
                figure.transform.position += Vector3.down * (hipPosition.y - HipAboveSeat - deckTop);
                hipPosition = hips.position;
                Vector3 figurePosition = figure.transform.position;
                pivot.position = new Vector3(pivot.position.x, hipPosition.y, hipPosition.z);
                figure.transform.position = figurePosition;
                seatTop = hipPosition.y - HipAboveSeat;
            }
            var rider = pivot.gameObject.AddComponent<RaftRider>();
            var serialized = new SerializedObject(rider);
            serialized.FindProperty("boat").objectReferenceValue = boat;
            serialized.FindProperty("side").enumValueIndex = (int)side;
            serialized.FindProperty("poseStart").floatValue = RiderPoseTime;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            posed = SkinnedBounds(skins);
            Debug.Log($"KEYBOARD_RAFT_RIDER: {label} {prefab} standing {raw.size.y:F2} m, scale {scale:F2}, seated {posed.size.y:F2} m tall, head {posed.max.y:F2} m and seat {seatTop:F2} m above the raft origin, pivot {pivot.localPosition:F2}");
        }

        /// <summary>World bounds of the skinned meshes in their current pose (renderer bounds keep the bind-pose box).</summary>
        private static Bounds SkinnedBounds(SkinnedMeshRenderer[] skins)
        {
            var baked = new Mesh();
            try
            {
                Bounds bounds = default; bool any = false;
                foreach (var skin in skins)
                {
                    skin.BakeMesh(baked, false);
                    Matrix4x4 toWorld = skin.localToWorldMatrix;
                    foreach (Vector3 v in baked.vertices)
                    {
                        Vector3 w = toWorld.MultiplyPoint3x4(v);
                        if (!any) { bounds = new Bounds(w, Vector3.zero); any = true; } else bounds.Encapsulate(w);
                    }
                }
                return bounds;
            }
            finally { Object.DestroyImmediate(baked); }
        }

        /// <summary>Copies one of the raft's barrels under a rower so the chair-height sitting pose has something to sit on.</summary>
        /// <summary>The pack's own paddles lie on the deck; the game animates its own pair of oars.</summary>
        private static void HidePackPaddles(GameObject raft)
        {
            foreach (var renderer in raft.GetComponentsInChildren<Renderer>(true))
            {
                string name = renderer.name.ToLowerInvariant();
                if (name.Contains("padel") || name.Contains("paddle") || name.Contains("oar")) renderer.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Scales the raft so its log slab is <see cref="DeckLength"/> long, drops the slab to the water line
        /// and hides whatever would still reach the low-log clearance (mast, yard, sail). Returns the slab
        /// renderers: those spanning nearly the whole length of the model, i.e. the logs.
        /// </summary>
        private static List<Renderer> FitRaft(GameObject raft)
        {
            List<Renderer> slab = SlabRenderers(raft);
            Bounds slabBounds = Encapsulate(slab);
            if (slabBounds.size.z < 0.1f) throw new InvalidOperationException("Raft slab has no length: " + RaftSourcePrefab);
            float planar = DeckLength / slabBounds.size.z;
            raft.transform.localScale = new Vector3(planar, Mathf.Min(planar, MaximumThicknessScale), planar);
            slabBounds = Encapsulate(slab);
            raft.transform.localPosition = new Vector3(0f, -LogDraft - slabBounds.min.y, 0f);
            foreach (var renderer in raft.GetComponentsInChildren<Renderer>(false))
                if (!slab.Contains(renderer) && renderer.bounds.max.y > MaximumHeight) renderer.gameObject.SetActive(false);
            return slab;
        }

        private static List<Renderer> SlabRenderers(GameObject raft)
        {
            var renderers = new List<Renderer>(raft.GetComponentsInChildren<Renderer>(false));
            float longest = 0f;
            foreach (var renderer in renderers) longest = Mathf.Max(longest, renderer.bounds.size.z);
            return renderers.FindAll(renderer => renderer.bounds.size.z >= longest * 0.8f);
        }

        private static Bounds Encapsulate(List<Renderer> renderers)
        {
            if (renderers.Count == 0) throw new InvalidOperationException("No renderers in " + RaftSourcePrefab);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Count; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        /// <summary>
        /// Footprint of the log slab in the boat's local space and the top of the deck surface: the slab is
        /// dense up to the deck top, so the first 5 cm layer holding under 2% of the slab's vertices marks
        /// where the deck ends and lashings or frames begin.
        /// </summary>
        private static Bounds DeckBounds(List<Renderer> slab, out float deckTop)
        {
            var vertices = new List<Vector3>();
            foreach (var renderer in slab)
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Matrix4x4 toRoot = filter.transform.localToWorldMatrix;
                foreach (Vector3 v in filter.sharedMesh.vertices) vertices.Add(toRoot.MultiplyPoint3x4(v));
            }
            if (vertices.Count == 0) throw new InvalidOperationException("Raft slab has no mesh vertices.");
            const float layer = 0.05f;
            var counts = new Dictionary<int, int>();
            int lowest = int.MaxValue;
            foreach (Vector3 v in vertices)
            {
                int bucket = Mathf.FloorToInt(v.y / layer);
                counts[bucket] = counts.TryGetValue(bucket, out int n) ? n + 1 : 1;
                lowest = Mathf.Min(lowest, bucket);
            }
            // Skip the sparse underside (log bottoms), then climb through the dense deck layers.
            float dense = vertices.Count * 0.02f;
            int top = lowest;
            while (counts.TryGetValue(top, out int n) && n < dense) top++;
            while (counts.TryGetValue(top, out int n) && n >= dense) top++;
            deckTop = top * layer;
            Bounds bounds = default; bool any = false;
            foreach (Vector3 v in vertices)
            {
                if (v.y > deckTop + 0.4f) continue;
                if (!any) { bounds = new Bounds(v, Vector3.zero); any = true; } else bounds.Encapsulate(v);
            }
            return bounds;
        }

        /// <summary>
        /// The pack ships Built-in "Standard" materials, which render magenta under URP. Each is mirrored once
        /// as a URP Lit material with the same colour under <see cref="MaterialFolder"/> and assigned here.
        /// </summary>
        private static void ConvertMaterials(GameObject raft)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) throw new InvalidOperationException("URP Lit shader not found.");
            var converted = new Dictionary<Material, Material>();
            foreach (var renderer in raft.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material source = materials[i];
                    if (source == null || source.shader == null || source.shader.name != "Standard") continue;
                    if (!converted.TryGetValue(source, out Material target))
                    {
                        string path = MaterialFolder + "/" + source.name + "_URP.mat";
                        target = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (target == null)
                        {
                            EnsureFolder(MaterialFolder);
                            target = new Material(lit) { name = source.name + "_URP" };
                            target.SetColor("_BaseColor", source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
                            target.SetFloat("_Metallic", source.HasProperty("_Metallic") ? source.GetFloat("_Metallic") : 0f);
                            // Matte like the Synty props around it; the pack's 0.5 glossiness reads as wet plastic.
                            target.SetFloat("_Smoothness", 0.25f);
                            AssetDatabase.CreateAsset(target, path);
                        }
                        converted[source] = target;
                    }
                    materials[i] = target;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static GameObject AddVisual(string path, Transform parent)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (source == null) throw new InvalidOperationException("Missing source prefab: " + path);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(source);
            visual.transform.SetParent(parent, false);
            // Source mesh colliders are non-convex. The dynamic boat uses its own simple hull.
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            return visual;
        }

        private static Transform AddOar(Transform parent, int side, float x, float y)
        {
            var pivot = new GameObject(side < 0 ? "Left oar" : "Right oar").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = new Vector3(side * x, y, -0.9f);
            // Blade tilted down enough to reach the water from the raised deck.
            pivot.localRotation = Quaternion.Euler(-22f, -side * 90f, 0f);
            var visual = new GameObject("Noddsay teardrop paddle").transform;
            visual.SetParent(pivot, false);
            visual.localScale = Vector3.one * 0.65f;
            visual.localPosition = new Vector3(0f, 0f, -1.05f);
            CarvedPaddleAsset.Configure(visual, side);
            return pivot;
        }

        private static void AddSeat(Transform parent, string name, float x, float y)
        {
            var seat = new GameObject(name).transform;
            seat.SetParent(parent, false);
            seat.localPosition = new Vector3(x, y, SeatZ);
        }
    }
}
