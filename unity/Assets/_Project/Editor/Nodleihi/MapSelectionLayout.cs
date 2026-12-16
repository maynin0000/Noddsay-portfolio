using System;
using System.Collections.Generic;
using System.Linq;
using Noddsay.Nodleihi.MapSelection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Explicit layout adjustment that preserves every authored camera angle.</summary>
    public static class MapSelectionLayout
    {
        private const string SurroundingGroup = "Surrounding archipelago • foreground and distant coasts";
        private static readonly Rect OverviewRegion = Rect.MinMaxRect(.31f, .22f, .95f, .83f);

        public static void Apply(MapDioramaRig rig)
        {
            if (!rig || !rig.lens || !rig.overview || rig.closeups == null || rig.closeups.Length < 2 ||
                !rig.closeups[0] || !rig.closeups[1])
                throw new ArgumentException("A complete map diorama and both closeup poses are required.");
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before adjusting the map layout.");
            if (rig.lens.orthographic) throw new InvalidOperationException("The map overview requires a perspective camera.");

            Transform river = FindRoot(rig, "01 • Poseidon's river");
            Transform desert = FindRoot(rig, "02 • Helios' dunes");
            MoveIsland(river, rig.closeups[0], new Vector3(-14, 0, 2));
            MoveIsland(desert, rig.closeups[1], new Vector3(25, 0, 19));

            float fieldOfView = rig.lens.fieldOfView;
            float aspect = rig.lens.aspect > 0 ? rig.lens.aspect : 16f / 9;
            Vector3[] points = BoundsCorners(rig, river, desert);
            FitOverview(rig, points, fieldOfView, aspect);
            ArrangeSurroundings(rig, fieldOfView, aspect);

            // Rebuild distances only after every coast has reached its final position.
            bool wasActive = rig.gameObject.activeSelf;
            bool cameraEnabled = rig.lens.enabled;
            try
            {
                // Coast baking deliberately excludes inactive islands; temporarily expose an inactive rig.
                // Keep its render camera dormant during that exposure and preserve both original states.
                if (!wasActive)
                {
                    rig.lens.enabled = false;
                    rig.gameObject.SetActive(true);
                }
                if (!rig.gameObject.activeInHierarchy)
                    throw new InvalidOperationException("Activate the map world's parent before baking its coastline.");
                MapSelectionCoastRefinement.Apply(rig);
            }
            finally
            {
                if (!wasActive)
                {
                    rig.gameObject.SetActive(false);
                    rig.lens.enabled = cameraEnabled;
                }
            }
            if (rig.TryGetComponent<MapDioramaPicking>(out var picking)) picking.InvalidateCache();
            Persist(rig);
            Debug.Log("[MapSelection208] Spaced the two islands and fitted the overview at " +
                rig.overview.localPosition.ToString("F2") + "; preserved camera rotations and field of view.");
        }

        private static Transform FindRoot(MapDioramaRig rig, string prefix)
        {
            var root = rig.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(prefix, StringComparison.Ordinal));
            if (!root) throw new InvalidOperationException("Map island is missing: " + prefix);
            return root;
        }

        private static void MoveIsland(Transform island, Transform closeup, Vector3 target)
        {
            if (!closeup) throw new InvalidOperationException("The destination closeup pose is missing.");
            Vector3 cameraPosition = closeup.position;
            Vector3 oldPosition = island.position;
            Undo.RecordObjects(new Object[] { island, closeup }, "Space map destinations");
            island.localPosition = target;
            // World-space delta also handles a closeup parented under an island without double movement.
            closeup.position = cameraPosition + island.position - oldPosition;
            Persist(island); Persist(closeup);
        }

        private static Vector3[] BoundsCorners(MapDioramaRig rig, params Transform[] islands)
        {
            var points = new List<Vector3>();
            Matrix4x4 worldToRig = rig.transform.worldToLocalMatrix;
            foreach (Transform island in islands)
            foreach (Renderer renderer in island.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || renderer.forceRenderingOff || !VisibleWithinIsland(renderer.transform, island)) continue;
                bool terrain = renderer.name.StartsWith("Sculpted jungle landform", StringComparison.Ordinal) ||
                    renderer.name == "Wind sculpted dune ridges";
                if (terrain && renderer.TryGetComponent<MeshFilter>(out var filter) &&
                    filter.sharedMesh && filter.sharedMesh.isReadable)
                {
                    // A terrain AABB includes empty corners around the curved coast and submerged skirts.
                    // Frame the visible land itself so those empty areas cannot push the camera farther away.
                    Matrix4x4 localToWorld = filter.transform.localToWorldMatrix;
                    int before = points.Count;
                    foreach (Vector3 vertex in filter.sharedMesh.vertices)
                    {
                        Vector3 world = localToWorld.MultiplyPoint3x4(vertex);
                        Vector3 local = worldToRig.MultiplyPoint3x4(world);
                        if (local.y >= OceanHeight(local.x, local.z) - .02f) points.Add(world);
                    }
                    if (points.Count > before) continue;
                }
                Bounds bounds = renderer.bounds;
                for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                for (int z = 0; z < 2; z++)
                    points.Add(new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                        y == 0 ? bounds.min.y : bounds.max.y, z == 0 ? bounds.min.z : bounds.max.z));
            }
            if (points.Count == 0) throw new InvalidOperationException("The two main islands contain no visible renderer bounds.");
            return points.ToArray();
        }

        private static bool VisibleWithinIsland(Transform node, Transform island)
        {
            // The scene may keep the whole menu rig inactive while it is being authored.
            for (Transform item = node; item; item = item.parent)
            {
                if (!item.gameObject.activeSelf) return false;
                if (item == island) return true;
            }
            return false;
        }

        private static void FitOverview(MapDioramaRig rig, Vector3[] worldPoints, float fieldOfView, float aspect)
        {
            Vector3 origin = rig.transform.position;
            Quaternion rotation = rig.overview.rotation;
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector3[] points = worldPoints.Select(p => inverse * (p - origin)).ToArray();
            float tangentY = Mathf.Tan(fieldOfView * .5f * Mathf.Deg2Rad);
            float tangentX = tangentY * aspect;
            var slopes = new Vector4((2 * OverviewRegion.xMin - 1) * tangentX,
                (2 * OverviewRegion.xMax - 1) * tangentX,
                (2 * OverviewRegion.yMin - 1) * tangentY,
                (2 * OverviewRegion.yMax - 1) * tangentY);
            float closest = points.Min(p => p.z) - Mathf.Max(.1f, rig.lens.nearClipPlane);
            float distance = 1;
            while (!AllowedPosition(points, closest - distance, slopes, out _, out _))
            {
                distance *= 2;
                if (distance > 100000) throw new InvalidOperationException("Could not fit the islands inside the overview region.");
            }
            float lower = closest - distance, upper = closest;
            // At a fixed camera depth every projected bounds corner gives a permitted X/Y interval.
            // Their intersection is monotonic with distance, so the nearest feasible depth is deterministic.
            for (int iteration = 0; iteration < 40; iteration++)
            {
                float middle = (lower + upper) * .5f;
                if (AllowedPosition(points, middle, slopes, out _, out _)) lower = middle;
                else upper = middle;
            }
            float depth = lower - .15f;
            AllowedPosition(points, depth, slopes, out Vector2 horizontal, out Vector2 vertical);
            Vector3 camera = new Vector3((horizontal.x + horizontal.y) * .5f,
                (vertical.x + vertical.y) * .5f, depth);
            Undo.RecordObject(rig.overview, "Fit map overview without changing its angle");
            rig.overview.position = origin + rotation * camera;
            Persist(rig.overview);
        }

        private static bool AllowedPosition(Vector3[] points, float cameraZ, Vector4 slopes,
            out Vector2 horizontal, out Vector2 vertical)
        {
            horizontal = new Vector2(float.NegativeInfinity, float.PositiveInfinity);
            vertical = new Vector2(float.NegativeInfinity, float.PositiveInfinity);
            foreach (Vector3 point in points)
            {
                float depth = point.z - cameraZ;
                if (depth <= 0) return false;
                horizontal.x = Mathf.Max(horizontal.x, point.x - slopes.y * depth);
                horizontal.y = Mathf.Min(horizontal.y, point.x - slopes.x * depth);
                vertical.x = Mathf.Max(vertical.x, point.y - slopes.w * depth);
                vertical.y = Mathf.Min(vertical.y, point.y - slopes.z * depth);
            }
            return horizontal.x <= horizontal.y && vertical.x <= vertical.y;
        }

        private static void ArrangeSurroundings(MapDioramaRig rig, float fieldOfView, float aspect)
        {
            Transform group = rig.transform.Find(SurroundingGroup);
            if (!group) return;
            var projectionObject = new GameObject("Temporary map layout projection") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var camera = projectionObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = fieldOfView;
                camera.aspect = aspect;
                camera.transform.SetPositionAndRotation(rig.overview.position, rig.overview.rotation);
                var seaPlane = new Plane(rig.transform.up, rig.transform.TransformPoint(Vector3.zero));
                PlaceSupport(rig, group, camera, seaPlane, "Near shore • cropped by overview", new Vector2(.62f, .70f));
                PlaceSupport(rig, group, camera, seaPlane, "Palm sandbar", new Vector2(.48f, .20f));
                PlaceSupport(rig, group, camera, seaPlane, "Eastern sandstone shoal", new Vector2(.92f, .34f));
                PlaceSupport(rig, group, camera, seaPlane, "Western headland", new Vector2(.40f, .65f));
            }
            finally { Object.DestroyImmediate(projectionObject); }
        }

        private static void PlaceSupport(MapDioramaRig rig, Transform group, Camera camera, Plane seaPlane,
            string name, Vector2 viewport)
        {
            Transform support = group.Find(name);
            if (!support) return;
            Ray ray = camera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0));
            if (!seaPlane.Raycast(ray, out float distance))
                throw new InvalidOperationException("The authored overview does not intersect the sea at " + name + ".");
            Vector3 local = rig.transform.InverseTransformPoint(ray.GetPoint(distance));
            local.y = OceanHeight(local.x, local.z) + .22f;
            Undo.RecordObject(support, "Place supporting coastline in the overview");
            support.position = rig.transform.TransformPoint(local);
            Persist(support);
        }

        private static float OceanHeight(float x, float z)
        {
            const float radius = 3500;
            float distance = Mathf.Sqrt(x * x + z * z);
            float curvature = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(50, 130, distance));
            return (Mathf.Sqrt(Mathf.Max(0, radius * radius - x * x - z * z)) - radius) * curvature - .22f;
        }

        private static void Persist(Object item)
        {
            EditorUtility.SetDirty(item);
            if (PrefabUtility.IsPartOfPrefabInstance(item)) PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }
    }
}
