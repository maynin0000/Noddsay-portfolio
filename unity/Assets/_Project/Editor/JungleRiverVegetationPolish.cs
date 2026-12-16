using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.EnvironmentSandbox;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Noddsay.Editor
{
    /// <summary>Repairs existing vegetation poses without rebuilding the scene or changing vendor assets.</summary>
    public static class JungleRiverVegetationPolish
    {
        private const float LeafClearHeight = 6f;
        private static readonly float[] OutwardSteps = { 0, 1.5f, 3, 4.5f, 6, 9, 12 };
        private static readonly float[] AlongSteps = { 0, 2, -2, 4, -4, 7, -7 };
        private static readonly float[] YawSteps = { 0, 45, -45, 180 };

        [MenuItem("noddsay/Sandbox/Polish Existing Jungle Vegetation")]
        public static void PolishCurrentScene()
        {
            if (SceneManager.GetActiveScene().path != TropicalRiverSandboxBuilder.ScenePath)
                throw new InvalidOperationException("Open the Stage01_River scene first.");
            Transform root = FindEnvironment();
            if (root == null) throw new InvalidOperationException("Open the jungle river sandbox first.");
            string report = Polish(root);
            JungleRiverFoliageMaterials.Apply(root);
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { JungleRiverFoliageMaterials.MaterialDirectory }))
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)));
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            EditorSceneManager.SaveScene(root.gameObject.scene);
            Debug.Log(report);
        }

        [MenuItem("noddsay/Sandbox/Validate Jungle Vegetation Placement")]
        public static void ValidateCurrentScene()
        {
            Transform root = FindEnvironment();
            if (root == null) throw new InvalidOperationException("Open the jungle river sandbox first.");
            Debug.Log(Validate(root));
        }

        /// <summary>Only changes problematic plants under the jungle and distant-jungle groups.</summary>
        public static string Polish(Transform environmentRoot, bool recordUndo = true)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Vegetation polish runs in Edit mode only.");
            var context = new Context(environmentRoot);
            Physics.SyncTransforms();
            Counts before = Measure(context);
            string backup = recordUndo ? SaveSnapshot(context) : "generated scene; no user poses replaced";
            int moved = 0, scaled = 0;
            var unresolved = new List<string>();
            int undoGroup = Undo.GetCurrentGroup();
            if (recordUndo) { Undo.IncrementCurrentGroup(); undoGroup = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Polish jungle vegetation"); }

            foreach (Plant plant in context.Plants)
            {
                Pose original = Pose.From(plant.Root);
                Pose start = original;
                if (plant.Root.name.StartsWith("SM_Env_Tree_Palm_02", StringComparison.Ordinal))
                {
                    // Use a yaw-independent diameter so candidate rotations cannot
                    // enlarge the footprint or trigger another shrink on the next run.
                    Pose unrotated = start;
                    unrotated.Rotation = Quaternion.identity;
                    Bounds footprint = BoundsOf(plant.Visual, unrotated);
                    float size = new Vector2(footprint.size.x, footprint.size.z).magnitude;
                    if (size > 12.001f) start.Scale *= 12f / size;
                }
                bool resized = (start.Scale - original.Scale).sqrMagnitude > 0.000001f;
                Issues initial = Inspect(context, plant, start);
                Pose accepted = start;
                bool found = initial.Total == 0;
                if (!found)
                {
                    float t = context.ClosestParameter(start.Position);
                    Vector3 right = TropicalRiverCourse.Right(t);
                    int side = Vector3.Dot(start.Position - TropicalRiverCourse.Center(t), right) < 0 ? -1 : 1;
                    Vector3 outward = right * side, along = TropicalRiverCourse.Tangent(t);
                    // Try the smallest translation first. A yaw change can rescue a leaning palm
                    // without pushing the whole tree to the far side of the jungle.
                    foreach (float distance in OutwardSteps)
                    {
                        foreach (float shift in AlongSteps)
                        {
                            foreach (float yaw in YawSteps)
                            {
                                Pose candidate = start;
                                candidate.Position += outward * distance + along * shift;
                                candidate.Rotation = Quaternion.AngleAxis(yaw, Vector3.up) * start.Rotation;
                                if (!Ground(context, plant, ref candidate)) continue;
                                if (Inspect(context, plant, candidate).Total != 0) continue;
                                accepted = candidate; found = true; break;
                            }
                            if (found) break;
                        }
                        if (found) break;
                    }
                }
                if (!found)
                {
                    // Keep the original placement if no safe candidate exists; the explicit
                    // palm size correction is still retained and reported for review.
                    accepted = start;
                    unresolved.Add(PathOf(plant.Root) + " [" + Inspect(context, plant, accepted) + "]");
                }
                bool changed = (accepted.Position - original.Position).sqrMagnitude > 0.000001f
                    || Quaternion.Angle(accepted.Rotation, original.Rotation) > 0.001f || resized;
                if (!changed) continue;
                if (recordUndo) Undo.RecordObject(plant.Root, "Polish jungle vegetation");
                plant.Root.SetPositionAndRotation(accepted.Position, accepted.Rotation);
                plant.Root.localScale = accepted.LocalScale(plant.Root);
                PrefabUtility.RecordPrefabInstancePropertyModifications(plant.Root);
                EditorUtility.SetDirty(plant.Root);
                if (resized) scaled++;
                if ((accepted.Position - original.Position).sqrMagnitude > 0.000001f
                    || Quaternion.Angle(accepted.Rotation, original.Rotation) > 0.001f) moved++;
            }
            Physics.SyncTransforms();
            Counts after = Measure(context);
            if (moved + scaled > 0) EditorSceneManager.MarkSceneDirty(environmentRoot.gameObject.scene);
            if (recordUndo) Undo.CollapseUndoOperations(undoGroup);
            string report = $"JUNGLE_PLACEMENT_POLISH plants={context.Plants.Count}, moved={moved}, scaled={scaled}\n"
                + $"Before: {before}\nAfter: {after}\nPose backup: {backup}\n"
                + $"Unresolved candidates: {unresolved.Count}";
            if (unresolved.Count > 0) report += "\n" + string.Join("\n", unresolved);
            WriteReport("placement-polish.txt", report);
            return report;
        }

        /// <summary>Reports static sampled geometry contacts, grounding and low river intrusions without editing.</summary>
        public static string Validate(Transform environmentRoot)
        {
            var context = new Context(environmentRoot);
            Physics.SyncTransforms();
            string report = "JUNGLE_PLACEMENT_VALIDATION " + Measure(context);
            WriteReport("placement-validation.txt", report);
            return report;
        }

        private static Transform FindEnvironment() => SceneManager.GetActiveScene().GetRootGameObjects()
            .FirstOrDefault(g => g.name.StartsWith("JUNGLE RIVER", StringComparison.Ordinal))?.transform;

        private static bool IsTree(string name) => name.StartsWith("SM_Env_Tree_", StringComparison.Ordinal);
        private static bool IsPlant(string name) => !name.Contains("_LOD") && (IsTree(name)
            || new[] { "SM_Env_Bush_", "SM_Env_Fern_", "SM_Env_Flowers_", "SM_Env_Ground_Cover_", "SM_Env_Creeper_", "SM_Env_Grass_" }
                .Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)));

        private sealed class Context
        {
            public readonly List<Plant> Plants = new List<Plant>();
            public readonly HashSet<Collider> Rocks = new HashSet<Collider>();
            public readonly List<Collider> Banks = new List<Collider>();
            public Collider[] Hits = new Collider[256];
            private readonly Dictionary<Vector2, float> closestParameters = new Dictionary<Vector2, float>();
            private const int ClosestParameterCacheLimit = 262144;

            public float ClosestParameter(Vector3 point)
            {
                // Reuse projections for vertically aligned vertices and repeated pose checks.
                // Exact XZ keys preserve corridor-edge accuracy on either side of a hairpin.
                var key = new Vector2(point.x, point.z);
                if (closestParameters.TryGetValue(key, out float parameter)) return parameter;
                parameter = TropicalRiverCourse.ClosestNormalizedTime(point);
                if (closestParameters.Count < ClosestParameterCacheLimit) closestParameters.Add(key, parameter);
                return parameter;
            }

            public Context(Transform root)
            {
                if (root == null) throw new ArgumentNullException(nameof(root));
                var cache = new Dictionary<Mesh, Vector3[]>();
                foreach (Transform group in root)
                {
                    if (group.name.StartsWith("01 ", StringComparison.Ordinal))
                        Banks.AddRange(group.GetComponentsInChildren<MeshCollider>(true).Where(c => c.name == "Left bank" || c.name == "Right bank"));
                    if (group.name.StartsWith("02 ", StringComparison.Ordinal) || group.name.StartsWith("04 ", StringComparison.Ordinal))
                        foreach (Collider collider in group.GetComponentsInChildren<Collider>(true))
                            if (collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy
                                && HasObstacleAncestor(collider.transform, group)) Rocks.Add(collider);
                    if (!group.name.StartsWith("03 ", StringComparison.Ordinal) && !group.name.StartsWith("05 ", StringComparison.Ordinal)) continue;
                    foreach (Transform transform in group.GetComponentsInChildren<Transform>(true))
                        if (transform.gameObject.activeInHierarchy && IsPlant(transform.name)
                            && !HasPlantAncestor(transform.parent, group)) Plants.Add(new Plant(transform, cache));
                }
                Plants.Sort((a, b) => string.CompareOrdinal(PathOf(a.Root), PathOf(b.Root)));
                if (Banks.Count != 2) throw new InvalidOperationException("Both generated bank colliders are required; no changes were made.");
            }
        }

        private static bool HasPlantAncestor(Transform t, Transform group)
        {
            for (; t != null && t != group; t = t.parent) if (IsPlant(t.name)) return true;
            return false;
        }
        private static bool HasObstacleAncestor(Transform t, Transform group)
        {
            for (; t != null && t != group; t = t.parent)
                if (t.name.Contains("Rock") || t.name.Contains("Ruins") || t.name.Contains("Dock")) return true;
            return false;
        }

        private sealed class Plant
        {
            public readonly Transform Root;
            public readonly bool Tree;
            public readonly Vector3[] Solid, Visual;
            public Plant(Transform root, Dictionary<Mesh, Vector3[]> cache)
            {
                Root = root; Tree = IsTree(root.name);
                var visual = new List<Vector3>();
                var lod = root.GetComponent<LODGroup>();
                IEnumerable<Renderer> renderers = lod != null && lod.lodCount > 0
                    ? lod.GetLODs()[0].renderers : root.GetComponentsInChildren<MeshRenderer>(true);
                foreach (Renderer renderer in renderers)
                {
                    if (renderer == null) continue;
                    MeshFilter filter = renderer.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null) AddPoints(visual, root, filter.transform, filter.sharedMesh, cache);
                }
                var solid = new List<Vector3>();
                if (Tree)
                    foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
                        if (collider.sharedMesh != null) AddPoints(solid, root, collider.transform, collider.sharedMesh, cache);
                Visual = visual.ToArray();
                Solid = solid.Count > 0 ? solid.ToArray() : Visual;
                if (Visual.Length == 0) throw new InvalidOperationException("No readable plant geometry: " + root.name);
            }
        }

        private static void AddPoints(List<Vector3> destination, Transform root, Transform meshTransform, Mesh mesh, Dictionary<Mesh, Vector3[]> cache)
        {
            if (!cache.TryGetValue(mesh, out Vector3[] points)) cache.Add(mesh, points = ReadSamples(mesh));
            Matrix4x4 matrix = root.worldToLocalMatrix * meshTransform.localToWorldMatrix;
            foreach (Vector3 point in points) destination.Add(matrix.MultiplyPoint3x4(point));
        }

        // The Editor API intentionally supports imported meshes with Read/Write disabled.
        // Edge samples retain long, bent trunks between their relatively sparse vertices.
        private static Vector3[] ReadSamples(Mesh mesh)
        {
            using (var array = MeshUtility.AcquireReadOnlyMeshData(mesh))
            using (var vertices = new NativeArray<Vector3>(array[0].vertexCount, Allocator.Temp))
            {
                Mesh.MeshData data = array[0]; data.GetVertices(vertices);
                var points = new Dictionary<Vector3Int, Vector3>();
                void Add(Vector3 p) { points[new Vector3Int(Mathf.RoundToInt(p.x * 8), Mathf.RoundToInt(p.y * 8), Mathf.RoundToInt(p.z * 8))] = p; }
                void Edge(Vector3 a, Vector3 b)
                {
                    int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a, b) / 0.4f), 1, 12);
                    for (int i = 0; i <= steps; i++) Add(Vector3.Lerp(a, b, i / (float)steps));
                }
                foreach (Vector3 p in vertices) Add(p);
                for (int sub = 0; sub < data.subMeshCount; sub++)
                {
                    SubMeshDescriptor descriptor = data.GetSubMesh(sub);
                    if (descriptor.topology != MeshTopology.Triangles) continue;
                    using (var indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp))
                    {
                        data.GetIndices(indices, sub);
                        for (int i = 0; i + 2 < indices.Length; i += 3)
                        {
                            Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                            Edge(a, b); Edge(b, c); Edge(c, a); Add((a + b + c) / 3f);
                        }
                    }
                }
                return points.Values.ToArray();
            }
        }

        private struct Pose
        {
            public Vector3 Position, Scale;
            public Quaternion Rotation;
            public Matrix4x4 Matrix => Matrix4x4.TRS(Position, Rotation, Scale);
            public static Pose From(Transform t) => new Pose { Position = t.position, Rotation = t.rotation, Scale = t.lossyScale };
            public Vector3 LocalScale(Transform t)
            {
                Vector3 parent = t.parent == null ? Vector3.one : t.parent.lossyScale;
                return new Vector3(Scale.x / parent.x, Scale.y / parent.y, Scale.z / parent.z);
            }
        }

        private static Bounds BoundsOf(Vector3[] points, Pose pose)
        {
            Matrix4x4 matrix = pose.Matrix;
            Bounds bounds = new Bounds(matrix.MultiplyPoint3x4(points[0]), Vector3.zero);
            foreach (Vector3 point in points) bounds.Encapsulate(matrix.MultiplyPoint3x4(point));
            return bounds;
        }

        private static bool BankHit(Context context, Vector3 foot, out RaycastHit nearest)
        {
            nearest = default; bool found = false;
            var ray = new Ray(new Vector3(foot.x, 100, foot.z), Vector3.down);
            foreach (Collider bank in context.Banks)
                if (bank.Raycast(ray, out RaycastHit hit, 200) && (!found || hit.distance < nearest.distance)) { nearest = hit; found = true; }
            return found;
        }

        private static Vector3 Foot(Plant plant, Pose pose)
        {
            if (plant.Tree) return pose.Position;
            Bounds b = BoundsOf(plant.Visual, pose);
            return new Vector3(b.center.x, b.min.y, b.center.z);
        }
        private static bool Ground(Context context, Plant plant, ref Pose pose)
        {
            Vector3 foot = Foot(plant, pose);
            if (!BankHit(context, foot, out RaycastHit hit) || hit.normal.y < 0.45f) return false;
            pose.Position.y += hit.point.y - foot.y - (plant.Tree ? 0.22f : 0.03f);
            return true;
        }

        private struct Issues
        {
            public bool Ground, Rock, Route, Neighbour;
            public int Total => (Ground ? 1 : 0) + (Rock ? 1 : 0) + (Route ? 1 : 0) + (Neighbour ? 1 : 0);
            public override string ToString() => $"ground={Ground}, rock={Rock}, route={Route}, trunkSpacing={Neighbour}";
        }

        private static Issues Inspect(Context context, Plant plant, Pose pose)
        {
            var issues = new Issues();
            Vector3 foot = Foot(plant, pose);
            if (!BankHit(context, foot, out RaycastHit hit)) issues.Ground = true;
            else issues.Ground = Mathf.Abs(foot.y - hit.point.y + (plant.Tree ? 0.22f : 0.03f)) > (plant.Tree ? 0.18f : 0.15f);
            if (plant.Tree)
                foreach (Plant other in context.Plants)
                    if (other != plant && other.Tree && Mathf.Abs(other.Root.position.y - pose.Position.y) < 3
                        && new Vector2(other.Root.position.x - pose.Position.x, other.Root.position.z - pose.Position.z).sqrMagnitude < 1.2f * 1.2f)
                    { issues.Neighbour = true; break; }
            Matrix4x4 matrix = pose.Matrix;
            // Heights are relative to the local water level (rapids climb, sky river, cave drop). One
            // projection per pose keeps the cheap height filter ahead of the per-vertex projection;
            // no plant straddles the plunge, the only place where the level changes within metres.
            float waterLevel = TropicalRiverCourse.SurfaceHeight(context.ClosestParameter(pose.Position));
            foreach (Vector3 local in plant.Visual)
            {
                Vector3 p = matrix.MultiplyPoint3x4(local);
                float aboveWater = p.y - waterLevel;
                if (aboveWater < -1 || aboveWater > LeafClearHeight) continue;
                float t = context.ClosestParameter(p);
                Vector3 delta = p - TropicalRiverCourse.Center(t);
                delta.y = 0;
                // A clamped nearest point at an endpoint must not extend the navigation
                // corridor indefinitely beyond the start or finish tangent plane.
                float along = Vector3.Dot(delta, TropicalRiverCourse.Tangent(t));
                if ((t <= 0.00001f && along < 0) || (t >= 0.99999f && along > 0)) continue;
                float clearRadius = Mathf.Max(0, TropicalRiverCourse.HalfWidth(t) - 0.8f);
                if (delta.sqrMagnitude < clearRadius * clearRadius) { issues.Route = true; break; }
            }
            var cells = new Dictionary<Vector3Int, Bounds>();
            foreach (Vector3 local in plant.Solid)
            {
                Vector3 p = matrix.MultiplyPoint3x4(local);
                if (p.y < foot.y + 0.25f) continue;
                Vector3 relative = p - pose.Position;
                var key = new Vector3Int(Mathf.FloorToInt(relative.x), Mathf.FloorToInt(relative.y / 0.75f), Mathf.FloorToInt(relative.z));
                if (cells.TryGetValue(key, out Bounds cell)) { cell.Encapsulate(p); cells[key] = cell; }
                else cells.Add(key, new Bounds(p, Vector3.zero));
            }
            foreach (Bounds cell in cells.Values)
            {
                Vector3 extents = cell.extents + Vector3.one * 0.12f;
                int count = Physics.OverlapBoxNonAlloc(cell.center, extents, context.Hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (count == context.Hits.Length)
                {
                    Array.Resize(ref context.Hits, context.Hits.Length * 2);
                    count = Physics.OverlapBoxNonAlloc(cell.center, extents, context.Hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                }
                for (int i = 0; i < count; i++) if (context.Rocks.Contains(context.Hits[i])) { issues.Rock = true; break; }
                if (!issues.Rock)
                    foreach (Collider rock in context.Rocks)
                        if (rock.bounds.Contains(cell.center) && InsideRock(rock, cell.center)) { issues.Rock = true; break; }
                if (issues.Rock) break;
            }
            return issues;
        }

        // An overlap query may miss a tiny sample wholly enclosed in a nonconvex
        // rock mesh. Opposing surface rays catch that case without changing any
        // collider, layer, or Physics.queriesHitBackfaces setting.
        private static bool InsideRock(Collider rock, Vector3 point)
        {
            Bounds b = rock.bounds;
            foreach (Vector3 axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
            {
                float reach = b.extents.magnitude + 1;
                if (!rock.Raycast(new Ray(point - axis * reach, axis), out RaycastHit a, reach * 2)
                    || !rock.Raycast(new Ray(point + axis * reach, -axis), out RaycastHit z, reach * 2)
                    || a.distance > reach || z.distance > reach) return false;
            }
            return true;
        }

        private struct Counts
        {
            public int Plants, Ground, Rock, Route, Neighbour, ProblemPlants;
            public override string ToString() => $"plants={Plants}, problemPlants={ProblemPlants}, rootFloatOrGrounding={Ground}, rockContacts={Rock}, lowRouteIntrusions={Route}, trunkSpacing={Neighbour}";
        }
        private static Counts Measure(Context context)
        {
            var result = new Counts { Plants = context.Plants.Count };
            foreach (Plant plant in context.Plants)
            {
                Issues issue = Inspect(context, plant, Pose.From(plant.Root));
                if (issue.Total > 0) result.ProblemPlants++;
                if (issue.Ground) result.Ground++; if (issue.Rock) result.Rock++;
                if (issue.Route) result.Route++; if (issue.Neighbour) result.Neighbour++;
            }
            return result;
        }

        [Serializable] private sealed class Snapshot { public string scene; public List<Entry> plants = new List<Entry>(); }
        [Serializable] private sealed class Entry { public string objectId, path; public Vector3 position, localScale; public Quaternion rotation; }
        private static string SaveSnapshot(Context context)
        {
            var snapshot = new Snapshot { scene = SceneManager.GetActiveScene().path };
            foreach (Plant p in context.Plants) snapshot.plants.Add(new Entry { objectId = GlobalObjectId.GetGlobalObjectIdSlow(p.Root).ToString(),
                path = PathOf(p.Root), position = p.Root.position, rotation = p.Root.rotation, localScale = p.Root.localScale });
            string directory = "Builds/JunglePolish"; Directory.CreateDirectory(directory);
            string path = directory + "/plant-poses-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".json";
            File.WriteAllText(path, JsonUtility.ToJson(snapshot, true)); return path;
        }
        private static string PathOf(Transform transform)
        {
            string path = transform.name + "[" + transform.GetSiblingIndex() + "]";
            for (Transform p = transform.parent; p != null; p = p.parent) path = p.name + "[" + p.GetSiblingIndex() + "]/" + path;
            return path;
        }
        private static void WriteReport(string name, string report)
        {
            Directory.CreateDirectory("Builds/JunglePolish"); File.WriteAllText("Builds/JunglePolish/" + name, report);
        }
    }
}
