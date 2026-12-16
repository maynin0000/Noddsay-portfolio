using System.Collections.Generic;
using Noddsay.Gameplay;
using UnityEngine;

namespace Noddsay.Desert
{
    // Semi-transparent triangles down the middle of the open desert road and across the oasis pond, pointing the race
    // direction, so the route reads against sand of the same colour. Rebuilt from a few numbers whenever enabled, so the
    // scene stores no per-marker data. No collider: DesertCarpetController stops at any collider that is not the road deck.
    // Submesh 0 lies on the road (first renderer material), submesh 1 floats on the pond (second material, drawn after the
    // transparent water).
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class DesertRouteMarkings : MonoBehaviour
    {
        [Tooltip("Course metres between markers; rounded so the lap divides evenly.")] public float spacing = 20f;
        [Tooltip("Triangle base width and base-to-point length in metres.")] public float width = 3f, length = 3.6f;
        [Tooltip("Height above the course surface (the road deck top is .045 m above it) or above the pond water.")]
        public float lift = .1f;
        [Tooltip("Course distance of the start/finish checker, which is kept clear.")] public float finishDistance = 586f;
        [Tooltip("Markers this close (horizontally, metres) to an item box are left out so they do not peek out under it.")]
        public float itemClearance = 3.5f;
        [Tooltip("Over the pond the line swings this far right of the centre, inside the bend, clear of the central platform.")]
        public float pondShift = 3f;

        private Mesh mesh;

        private void OnEnable() => Rebuild();

        private void OnDisable()
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
            mesh = null;
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            var items = new List<Vector3>();
            foreach (var box in FindObjectsByType<ItemPickupBox>(FindObjectsInactive.Include)) items.Add(box.transform.position);
            var vertices = new List<Vector3>();
            var road = new List<int>();
            var pond = new List<int>();
            float back = length * .4f, ahead = length - back;
            int count = Mathf.Max(1, Mathf.RoundToInt(DesertLoopCourse.Length / spacing));
            float step = DesertLoopCourse.Length / count;
            for (int k = 0; k < count; k++)
            {
                float s = (k + .5f) * step;
                if (!Open(s - back) || !Open(s + ahead) || NearItem(s, items)) continue;
                bool water = OverPond(s - back, width) || OverPond(s + ahead, 0);
                var triangles = water ? pond : road;
                // An isosceles triangle turned along its own base-to-point line, so it stays symmetric where the line
                // swings out over the pond. The road deck is level across, so the base corners share the base height.
                Vector3 baseCentre = Point(s - back, water), tip = Point(s + ahead, water);
                Vector3 side = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(tip - baseCentre, Vector3.up).normalized) * (width * .5f);
                int i = vertices.Count;
                // Left back, point, right back: clockwise seen from above, so the face points up.
                vertices.Add(transform.InverseTransformPoint(baseCentre - side));
                vertices.Add(transform.InverseTransformPoint(tip));
                vertices.Add(transform.InverseTransformPoint(baseCentre + side));
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }
            if (mesh == null) mesh = new Mesh { name = "Desert route markings", hideFlags = HideFlags.DontSave };
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(vertices.ConvertAll(_ => Vector3.up));
            mesh.subMeshCount = 2;
            mesh.SetTriangles(road, 0);
            mesh.SetTriangles(pond, 1);
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            if (Application.isPlaying) mesh.UploadMeshData(true);
        }

        // World position on the marker line: the course centre, swung aside over the pond, lifted off the road or water.
        private Vector3 Point(float distance, bool water)
        {
            Vector3 p = DesertOasisSurface.Position(distance) + DesertLoopCourse.Right(distance) * Shift(distance);
            if (water) p.y = Mathf.Max(p.y, DesertOasisSurface.WaterLevel);
            return p + Vector3.up * lift;
        }

        // The course centre line passes the pond's central platform (an obstacle) within a metre; the shift fades in
        // from the shore so the line stays continuous with the road markers.
        private float Shift(float distance) => pondShift * Mathf.SmoothStep(0f, 1f,
            (1.15f - DesertOasisSurface.PondMeasure(DesertLoopCourse.At(distance))) / .6f);

        // The deck is cut where the pond measure drops below 1.09; the margin keeps a marker off the shore line.
        private static bool OverPond(float distance, float span)
        {
            for (int side = -1; side <= 1; side++)
                if (DesertOasisSurface.PondMeasure(DesertLoopCourse.At(distance) + DesertLoopCourse.Right(distance) * (side * span * .5f)) < 1.15f)
                    return true;
            return false;
        }

        private bool NearItem(float distance, List<Vector3> items)
        {
            Vector3 centre = DesertOasisSurface.Position(distance);
            // Height check: the upper branch passes over the cave's item row.
            foreach (var item in items)
                if (Mathf.Abs(item.y - centre.y) < 3f
                    && new Vector2(item.x - centre.x, item.z - centre.z).sqrMagnitude < itemClearance * itemClearance) return true;
            return false;
        }

        // Closed where the road is enclosed or already marked: the treasure cavern, the sphinx dais and the start/finish checker.
        private bool Open(float distance)
        {
            float s = Mathf.Repeat(distance, DesertLoopCourse.Length);
            if (s > DesertAdventureZones.PalaceEntry - 5f && s < DesertAdventureZones.PalaceExit + 6f) return false;
            if (Mathf.Abs(s - DesertLoopCourse.SphinxDistance) < 14f) return false;
            return Mathf.Repeat(s - finishDistance + 7f, DesertLoopCourse.Length) >= 15f;
        }
    }
}
