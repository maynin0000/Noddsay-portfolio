using Noddsay.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Noddsay.Editor
{
    [CustomEditor(typeof(RiverBoostRow))]
    public sealed class RiverBoostRowEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var row = (RiverBoostRow)target;
            bool placedInScene = row.gameObject.scene.IsValid() && PrefabStageUtility.GetPrefabStage(row.gameObject) == null;
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck())
            {
                // An edited lane pattern also sets the lane count, so the directions shown are the directions placed.
                if (row.LanePattern.Length > 0 && row.LanePattern.Length != row.Lanes.Length) RiverBoostPlacement.ApplyLanePattern(row, row.LanePattern);
                else RiverBoostSetup.ArrangeRow(row, placedInScene);
            }
            EditorGUILayout.HelpBox($"{row.Lanes.Length} lanes | {row.Pattern} | centred pivot | yellow: forward, red: reverse", MessageType.Info);
            if (GUILayout.Button("Centre and Space Lanes")) RiverBoostSetup.ArrangeRow(row, false);
            using (new EditorGUI.DisabledScope(!placedInScene))
                if (GUILayout.Button("Fit to River Surface and Route")) RiverBoostSetup.ArrangeRow(row, true);
        }
    }
}
