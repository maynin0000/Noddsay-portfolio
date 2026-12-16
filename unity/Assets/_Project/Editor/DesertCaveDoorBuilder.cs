using System.Linq;
using Noddsay.Desert;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    // A double door across the treasure-cave mouth ("Deep entrance facade"). Both leaves are Low Poly Arabian City Pack fort
    // doors, stretched to the widened opening and hung from hinge frames just inside the facade. DesertCaveDoor swings them
    // into the cave when the first carpet comes close and leaves them open. No colliders. Re-running replaces the door.
    public static class DesertCaveDoorBuilder
    {
        private const string RootName = "CAVE | treasure door";
        private const string Pieces = "Assets/Low Poly Arabian City Pack/Prefabs/Pieces/Fort Set/";
        // Legacy course distance of the entrance facade (DesertUndergroundBuilder.Start).
        private const float CaveStart = 45f;
        // The door line sits this far past the facade's line, inside its opening (which runs from -1.8 m to +1 m).
        private const float Inset = .4f;
        // Hinges stand inside the jambs (the opening's half width is HalfWidth + 1 after the road widening), far enough out
        // that an open leaf's thickness stays clear of a carpet yawed 45 degrees at the lane edge.
        private const float HingeOut = 1.7f;
        // Leaf top where the two leaves meet: above the 8.6 m opening (hidden by the lintel) and under the 9.5 m cave ceiling.
        private const float Height = 9.3f;
        // The leaves reach this far below the door line's floor. The road drops into the cave, so an open leaf would
        // otherwise float over it; while the door is closed this part is under the road.
        private const float Sink = 2.5f;
        // Open leaves lie against the cave walls: each tip ends this far from the centre line (walls stand at about 15.4 m
        // at 4 m height once the cave widens, so the decor between road and wall stays in front of the leaf).
        private const float WallReach = 14.8f;

        [MenuItem("noddsay/Sandbox/Build Treasure Cave Door")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Exit Play mode first.");
            var world = GameObject.Find("EGYPT | dunes, pyramids and ancient road");
            if (!world || !GameObject.Find("Deep entrance facade")) throw new System.InvalidOperationException("Desert scene is not open.");
            Undo.IncrementCurrentGroup(); Undo.SetCurrentGroupName("Treasure cave door"); int group = Undo.GetCurrentGroup();
            foreach (var old in world.transform.Cast<Transform>().Where(t => t.name == RootName).ToList()) Undo.DestroyObjectImmediate(old.gameObject);

            float d = DesertLoopCourse.FromLegacy(CaveStart) + Inset;
            var forward = DesertLoopCourse.Tangent(d); forward.y = 0; forward.Normalize();
            // Local +z faces the approaching carpets, so local +x is the course's left.
            var root = new GameObject(RootName).transform; root.SetParent(world.transform, false);
            root.SetPositionAndRotation(DesertOasisSurface.Position(d) - Vector3.up * .2f, Quaternion.LookRotation(-forward));
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Treasure cave door");

            float half = DesertLoopCourse.HalfWidth + HingeOut;
            var leftHinge = Leaf(root, "fort_door_left", "Left door hinge", half);   // reaches toward local -x, the centre
            var rightHinge = Leaf(root, "fort_door_right", "Right door hinge", -half); // reaches toward local +x, the centre
            var door = Undo.AddComponent<DesertCaveDoor>(root.gameObject);
            var data = new SerializedObject(door);
            data.FindProperty("leftHinge").objectReferenceValue = leftHinge;
            data.FindProperty("rightHinge").objectReferenceValue = rightHinge;
            data.FindProperty("courseDistance").floatValue = d;
            data.FindProperty("leftOpenYaw").floatValue = OpenYaw(leftHinge, -1, d, half);
            data.FindProperty("rightOpenYaw").floatValue = OpenYaw(rightHinge, 1, d, half);
            data.ApplyModifiedPropertiesWithoutUndo();

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            Debug.Log($"[CaveDoor] built at course {d:F1} m, hinges {half * 2:F1} m apart, {Height} m tall, open yaw L {data.FindProperty("leftOpenYaw").floatValue:F1} / R {data.FindProperty("rightOpenYaw").floatValue:F1}");
        }

        private static Transform Leaf(Transform root, string piece, string name, float x)
        {
            var hinge = new GameObject(name).transform;
            hinge.SetParent(root, false); hinge.localPosition = new Vector3(x, 0, 0);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Pieces + piece + ".prefab");
            if (!source) throw new System.InvalidOperationException("Missing door piece: " + piece);
            var leaf = (GameObject)PrefabUtility.InstantiatePrefab(source, root.gameObject.scene);
            leaf.transform.SetParent(hinge, false);
            // The mesh is 2 m wide with its pivot on the hinge edge, and 2.8 m tall at the free edge with the pivot at mid height.
            float sy = (Height + Sink) / 2.8f;
            leaf.transform.localPosition = new Vector3(0, 1.4f * sy - Sink, 0);
            leaf.transform.localRotation = Quaternion.identity;
            leaf.transform.localScale = new Vector3((DesertLoopCourse.HalfWidth + HingeOut) / 2f, sy, 2f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(leaf.transform);
            foreach (var c in leaf.GetComponentsInChildren<Collider>(true)) { c.enabled = false; PrefabUtility.RecordPrefabInstancePropertyModifications(c); }
            return hinge;
        }

        // Yaw that swings a leaf from closed (hinge to centre line) until its tip touches the wall line at WallReach on its
        // own side (side -1 = course left). Following the wall keeps the leaf out of the lane on the bend just inside.
        private static float OpenYaw(Transform hinge, int side, float doorDistance, float length)
        {
            var closed = DesertOasisSurface.Position(doorDistance) - hinge.position; closed.y = 0;
            for (float d = doorDistance; d < doorDistance + 40f; d += .05f)
            {
                var wall = DesertOasisSurface.Position(d) + DesertLoopCourse.Right(d) * (side * WallReach) - hinge.position; wall.y = 0;
                if (wall.magnitude >= length) return Vector3.SignedAngle(closed, wall, Vector3.up);
            }
            throw new System.InvalidOperationException("Cave wall line not found for the door leaf.");
        }
    }
}
