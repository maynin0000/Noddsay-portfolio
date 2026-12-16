using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using Noddsay.Nodleihi.Characters;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Nodleihi.Editor
{
    /// <summary>Exercises every supplied rig on both oars, including the torso's stroke/duck overlays.</summary>
    [InitializeOnLoad]
    public static class NodleihiCharacterValidation
    {
        private const string Key = "Nodleihi.ValidateCharacters";
        private static KeyboardRowingBoat boat;
        private static NodleihiCharacter[] catalog;
        private static int character, phase;
        private static double started;
        private static readonly List<object> checks = new List<object>();
        static NodleihiCharacterValidation()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
                if (change == PlayModeStateChange.ExitingPlayMode) EditorApplication.update -= Tick;
            };
        }
        [MenuItem("noddsay/Nodleihi/Validate All Character Seats")]
        public static void Run()
        {
            SessionState.SetBool(Key, true);
            if (EditorApplication.isPlaying) Begin(); else Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }
        private static void Begin()
        {
            SessionState.SetBool(Key, false);
            catalog = Enumerable.Range(1, 8).Select(i => AssetDatabase.LoadAssetAtPath<NodleihiCharacter>($"Assets/_Project/Settings/Characters/Nodleihi/Character{i:00}.asset")).ToArray();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Boats/Nodleihi/NodleihiRaceRaft.prefab");
            float t = EnvironmentSandbox.TropicalRiverCourse.ParameterAtDistance(8);
            var position = EnvironmentSandbox.TropicalRiverCourse.Center(t);
            position.y = EnvironmentSandbox.TropicalRiverCourse.SurfaceHeight(t) + .03f;
            boat = UnityEngine.Object.Instantiate(source, position, Quaternion.identity).GetComponent<KeyboardRowingBoat>();
            boat.Body.isKinematic = false; boat.Body.constraints = RigidbodyConstraints.FreezeAll; boat.KeyboardInput = false;
            character = phase = 0; checks.Clear();
            Place(); EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        private static void Place()
        {
            boat.SetDucking(KeyboardRowingBoat.OarSide.Left, false);
            boat.SetDucking(KeyboardRowingBoat.OarSide.Right, false);
            NodleihiRaftCharacters.Apply(boat, catalog, new[]{character, character, character, character}, 0);
            phase = 0; started = EditorApplication.timeSinceStartup;
        }
        private static void Tick()
        {
            try
            {
                double age = EditorApplication.timeSinceStartup - started;
                if (age < (phase == 1 ? .12 : .5)) return;
                string action = phase == 0 ? "rest" : phase == 1 ? "stroke" : "duck";
                foreach (var rider in boat.GetComponentsInChildren<RaftRider>())
                {
                    float error = Mathf.Max(rider.LeftHandGripError, rider.RightHandGripError);
                    checks.Add(new { character = character + 1, side = rider.Side.ToString(), action, handErrorMeters = error });
                    if (!rider.HasPaddleGrip || !float.IsFinite(error) || error > .05f)
                        throw new InvalidOperationException($"Char{character + 1:00}/{rider.Side}/{action}: hand error {error:0.000}m");
                }
                if (phase == 0)
                {
                    if (!boat.TryStroke(KeyboardRowingBoat.OarSide.Left) || !boat.TryStroke(KeyboardRowingBoat.OarSide.Right))
                        throw new InvalidOperationException("The stroke fixture did not accept real left/right input.");
                }
                if (phase == 1)
                {
                    boat.SetDucking(KeyboardRowingBoat.OarSide.Left, true);
                    boat.SetDucking(KeyboardRowingBoat.OarSide.Right, true);
                }
                phase++; started = EditorApplication.timeSinceStartup;
                if (phase < 3) return;
                character++;
                if (character < 8) Place(); else Finish(null);
            }
            catch (Exception ex) { Finish(ex.ToString()); }
        }
        private static void Finish(string error)
        {
            EditorApplication.update -= Tick;
            if (boat) UnityEngine.Object.Destroy(boat.gameObject);
            Directory.CreateDirectory("output/unity-nodleihi");
            File.WriteAllText("output/unity-nodleihi/character-seat-validation.json", JsonConvert.SerializeObject(new { success = error == null, checks, error }, Formatting.Indented));
            if (error == null) Debug.Log("[Nodleihi] All 8 character rigs passed left/right seat, stroke and duck checks.");
            else Debug.LogError(error);
        }
    }
}
