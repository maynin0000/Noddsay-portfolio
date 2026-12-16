using System;
using System.IO;
using System.Linq;
using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Noddsay.Editor
{
    /// <summary>Tests the loaded scene's serialized bindings through FakeMotionSource.Update, using a temporary virtual keyboard.</summary>
    [InitializeOnLoad]
    public static class VisionLiveKeyboardCheck
    {
        private static Keyboard device;
        private static Keyboard originalKeyboard;
        private static VisionTeamBoatDriver driver;
        private static int[] before;
        private static double until;
        static VisionLiveKeyboardCheck() => EditorApplication.update += Tick;
        public static void Run()
        {
            if (!EditorApplication.isPlaying || device != null) throw new InvalidOperationException("Run once in Play mode.");
            driver = UnityEngine.Object.FindObjectsByType<VisionTeamBoatDriver>(FindObjectsSortMode.None).Single();
            var source = driver.Router.MotionSourceComponent as FakeMotionSource;
            if (source == null || !source.HasValidKeyboardBindings) throw new InvalidOperationException("The actual scene has no valid keyboard bindings.");
            before = driver.Router.Players.Select(p => Count(p.Player)).ToArray();
            originalKeyboard = Keyboard.current ?? InputSystem.devices.OfType<Keyboard>().FirstOrDefault();
            device = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(device, new KeyboardState(source.KeyboardBindings.players.Select(p => p.forward).ToArray()));
            until = EditorApplication.timeSinceStartup + 1;
        }
        private static int Count(int player)
        {
            var p = driver.Router.Player(player); var boat = driver.BoatOf(p.Team);
            return boat == null ? -1 : p.Side == OarSide.Left ? boat.LeftStrokes : boat.RightStrokes;
        }
        private static void Tick()
        {
            if (device == null || EditorApplication.timeSinceStartup < until) return;
            try
            {
                var counts = driver.Router.Players.Select(p => Count(p.Player)).ToArray();
                bool ok = counts.Select((value, i) => value == before[i] + 1).All(value => value);
                Directory.CreateDirectory("Artifacts/Vision179");
                File.WriteAllText("Artifacts/Vision179/loaded-scene-keyboard.txt", (ok ? "PASS" : "FAIL")
                    + " loaded scene keyboard -> Fake.Update -> router -> all four oars\nBefore=" + string.Join(",", before)
                    + "\nAfter=" + string.Join(",", counts) + "\nFocus=" + (EditorWindow.focusedWindow != null ? EditorWindow.focusedWindow.GetType().Name : "none"));
                Debug.Log("LOADED_SCENE_KEYBOARD_" + (ok ? "PASS" : "FAIL"));
            }
            finally
            {
                InputSystem.RemoveDevice(device); device = null;
                if (originalKeyboard != null && originalKeyboard.added) originalKeyboard.MakeCurrent();
                originalKeyboard = null;
            }
        }
    }
}
