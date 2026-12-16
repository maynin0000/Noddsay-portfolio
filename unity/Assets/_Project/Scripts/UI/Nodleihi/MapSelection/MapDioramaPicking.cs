using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Noddsay.Nodleihi.MapSelection
{
    /// <summary>Menu-only geometry picking. It adds no colliders or gameplay physics queries.</summary>
    [DisallowMultipleComponent]
    public sealed class MapDioramaPicking : MonoBehaviour
    {
        [Tooltip("Selectable island roots in the same order as the presentation's destination cards.")]
        public Transform[] destinations;

        private sealed class Geometry
        {
            public Vector3[] vertices;
            public int[] triangles;
        }

        private struct Candidate
        {
            public MeshFilter filter;
            public MeshRenderer renderer;
            public int destination;
        }

        private readonly List<Candidate> candidates = new List<Candidate>();
        private readonly List<MeshFilter> filters = new List<MeshFilter>();
        private readonly Dictionary<Mesh, Geometry> geometry = new Dictionary<Mesh, Geometry>();
        private Transform[] cachedDestinations;
        private bool dirty = true;

        /// <summary>Returns the visible island index, or -1 for sea, sky and nonselectable scenery.</summary>
        public int Pick(Ray ray)
        {
            if (ray.direction.sqrMagnitude < .000001f || !gameObject.activeInHierarchy) return -1;
            EnsureCandidates();
            Vector3 origin = ray.origin, direction = ray.direction.normalized;
            ray = new Ray(origin, direction);
            float nearest = float.PositiveInfinity;
            int selected = -1;
            foreach (var candidate in candidates)
            {
                var filter = candidate.filter;
                var renderer = candidate.renderer;
                if (!filter || !renderer || !renderer.enabled || renderer.forceRenderingOff ||
                    !filter.gameObject.activeInHierarchy || !filter.sharedMesh ||
                    !renderer.bounds.IntersectRay(ray, out float broadDistance) || broadDistance > nearest) continue;

                Mesh mesh = filter.sharedMesh;
                Matrix4x4 inverse = filter.transform.worldToLocalMatrix;
                Vector3 localOrigin = inverse.MultiplyPoint3x4(origin);
                Vector3 localDirection = inverse.MultiplyVector(direction);
                var localRay = new Ray(localOrigin, localDirection);
                if (!mesh.bounds.IntersectRay(localRay, out float boxDistance)) continue;

                if (!geometry.TryGetValue(mesh, out var data))
                {
                    data = new Geometry();
                    if (mesh.isReadable)
                    {
                        data.vertices = mesh.vertices;
                        // Generated terrain and the static menu models use triangle topology.
                        // Other topologies use the same oriented bounds fallback as unreadable FBX assets.
                        bool triangles = true;
                        for (int sub = 0; sub < mesh.subMeshCount; sub++)
                            triangles &= mesh.GetTopology(sub) == MeshTopology.Triangles;
                        if (triangles) data.triangles = mesh.triangles;
                    }
                    geometry.Add(mesh, data);
                }

                float hit;
                if (data.vertices != null && data.triangles != null)
                {
                    // Keep this vector unnormalised: t then remains a distance along the world ray,
                    // even when an island or its source model has a nonuniform scale.
                    hit = IntersectTriangles(localOrigin, localDirection, data.vertices, data.triangles, nearest);
                }
                else
                {
                    Vector3 worldHit = filter.transform.TransformPoint(localRay.GetPoint(boxDistance));
                    hit = Vector3.Dot(worldHit - origin, direction);
                }
                if (hit < 0 || hit >= nearest) continue;
                nearest = hit;
                // Nonselectable foreground coasts also occlude islands behind them.
                selected = candidate.destination;
            }
            return selected;
        }

        public void InvalidateCache()
        {
            dirty = true;
            geometry.Clear();
        }

        private void OnValidate() => InvalidateCache();
        private void OnTransformChildrenChanged() => dirty = true;
        private void OnDestroy()
        {
            candidates.Clear(); filters.Clear(); geometry.Clear(); cachedDestinations = null;
        }

        private void EnsureCandidates()
        {
            int count = destinations == null ? 0 : destinations.Length;
            if (!dirty && cachedDestinations != null && cachedDestinations.Length == count)
            {
                bool same = true;
                for (int i = 0; i < count; i++) same &= cachedDestinations[i] == destinations[i];
                if (same) return;
            }
            dirty = false;
            cachedDestinations = destinations == null ? new Transform[0] : (Transform[])destinations.Clone();
            candidates.Clear();
            GetComponentsInChildren(true, filters);
            foreach (var filter in filters)
            {
                if (!filter || !filter.sharedMesh || filter.name == "Horizon ocean" ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer)) continue;
                int destination = -1;
                for (int i = 0; i < count; i++)
                    if (destinations[i] && filter.transform.IsChildOf(destinations[i])) { destination = i; break; }
                if (destination < 0 && !HasOpaqueSurface(renderer)) continue;
                candidates.Add(new Candidate { filter = filter, renderer = renderer, destination = destination });
            }
        }

        private static bool HasOpaqueSurface(MeshRenderer renderer)
        {
            foreach (Material material in renderer.sharedMaterials)
                if (material && material.renderQueue <= (int)RenderQueue.GeometryLast) return true;
            return false;
        }

        private static float IntersectTriangles(Vector3 origin, Vector3 direction, Vector3[] vertices,
            int[] indices, float limit)
        {
            float closest = limit;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                Vector3 a = vertices[indices[i]], edge1 = vertices[indices[i + 1]] - a,
                    edge2 = vertices[indices[i + 2]] - a;
                Vector3 p = Vector3.Cross(direction, edge2);
                float determinant = Vector3.Dot(edge1, p);
                if (Mathf.Abs(determinant) < .0000001f) continue;
                float inverse = 1 / determinant;
                Vector3 offset = origin - a;
                float u = Vector3.Dot(offset, p) * inverse;
                if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(offset, edge1);
                float v = Vector3.Dot(direction, q) * inverse;
                if (v < 0 || u + v > 1) continue;
                float distance = Vector3.Dot(edge2, q) * inverse;
                if (distance >= 0 && distance < closest) closest = distance;
            }
            return closest;
        }
    }
}
