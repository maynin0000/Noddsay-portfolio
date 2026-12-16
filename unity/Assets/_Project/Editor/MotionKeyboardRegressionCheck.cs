using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Noddsay.Motion;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Noddsay.Editor
{
    /// <summary>Exercises configured keys through a virtual keyboard and the actual FakeMotionSource polling method.</summary>
    [InitializeOnLoad]
    public static class MotionKeyboardRegressionCheck
    {
        private const string RunKey = "Noddsay.KeyboardRegression";
        static MotionKeyboardRegressionCheck() => EditorApplication.update += Tick;
        public static void Verify()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch fixture only.");
            SessionState.SetBool(RunKey, true);
            Noddsay.Nodleihi.Editor.StagePlaytestLauncher.EnterStandalonePlaymode();
        }
        private static void Tick()
        {
            if (!SessionState.GetBool(RunKey, false) || !EditorApplication.isPlaying || Time.time < .2f) return;
            SessionState.SetBool(RunKey, false);
            Run();
        }
        private static void Run()
        {
            var results = new List<string>();
            Keyboard keyboard = null;
            var originalSettings = InputSystem.settings;
            try
            {
                var settings = UnityEngine.Object.Instantiate(originalSettings);
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
                InputSystem.settings = settings;
                var bindings = MotionKeyboardBindingsAsset.Load();
                Check(bindings.Validate(out _), "versioned keyboard asset has valid unique slots and keys", results);
                var source = new GameObject("Keyboard regression source").AddComponent<FakeMotionSource>();
                source.KeyboardBindings = bindings;
                using var core = new VisionInputCore(() => 0);
                core.SetSource(source); core.SetRound(RoundState.Start);
                for (int slot = 1; slot <= VisionPlayerState.PlayerCount; slot++) source.Input.SetTracking(slot, TrackingState.Tracked);
                var gestures = new List<GestureEvent>(); var strokes = new List<StrokeEvent>();
                core.GestureReceived += gestures.Add; core.StrokeReceived += (_, stroke) => strokes.Add(stroke);
                for (int slot = 1; slot <= VisionPlayerState.PlayerCount; slot++) Request(core, slot, slot);
                keyboard = InputSystem.AddDevice<Keyboard>();
                Press(source, keyboard, Key.K);
                Check(gestures.Count == 1 && gestures[0].playerSlot == 3 && gestures[0].team == Team.B,
                    "physical K key emits only 3P Bow; count=" + gestures.Count + " key=" + keyboard.kKey.wasPressedThisFrame
                    + " selected=" + source.SimulatedGesture + " round=" + source.Input.Round + " tracking=" + source.GetTracking(3), results);
                Press(source, keyboard, Key.L);
                Check(gestures.Count == 2 && gestures[1].playerSlot == 4 && core.PendingRequests == 2,
                    "physical L key emits only 4P Bow; A remains pending", results);
                Press(source, keyboard, Key.H); Press(source, keyboard, Key.J);
                Check(gestures.Count == VisionPlayerState.PlayerCount && core.PendingRequests == 0,
                    "A keys complete only A requests", results);
                Press(source, keyboard, Key.Digit3); Press(source, keyboard, Key.R);
                Check(strokes.Count == 2 && strokes[0].playerSlot == 3 && strokes[0].direction == StrokeDirection.Forward
                    && strokes[1].playerSlot == 4 && strokes[1].direction == StrokeDirection.Backward,
                    "configured B rowing keys preserve slot and direction", results);
                var changed = UnityEngine.Object.Instantiate(bindings);
                foreach (var row in changed.players) if (row.playerSlot == 3) row.gesture = Key.P;
                source.KeyboardBindings = changed; Request(core, 10, 3);
                Press(source, keyboard, Key.K);
                Check(core.PendingRequests == 1, "old key stops working after binding data changes", results);
                Press(source, keyboard, Key.P);
                Check(core.PendingRequests == 0 && gestures[gestures.Count - 1].playerSlot == 3,
                    "new key works without changing game or source code", results);
                changed.players[1].gesture = changed.players[0].gesture;
                Check(!changed.Validate(out _), "overlapping keys are rejected", results);
                Finish(results, true);
            }
            catch (Exception e) { results.Add(e.ToString()); Finish(results, false); }
            finally { if (keyboard != null) InputSystem.RemoveDevice(keyboard); InputSystem.settings = originalSettings; }
        }
        private static void Request(VisionInputCore core, int id, int slot) => core.Request(new MotionRequest
        { requestId = id, playerSlot = slot, team = (Team)((slot - 1) / 2), motionCodes = new[] { MotionCode.Bow }, windowMs = 3000 });
        private static void Press(FakeMotionSource source, Keyboard keyboard, Key key)
        {
            // Apply virtual device state directly: batch Editor focus must not discard queued key events.
            InputSystem.Update(); InputState.Change(keyboard, new KeyboardState());
            InputSystem.Update(); InputState.Change(keyboard, new KeyboardState(key));
            typeof(FakeMotionSource).GetMethod("PollKeyboard", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(source, new object[] { keyboard });
        }
        private static void Check(bool ok, string label, List<string> results)
        { if (!ok) throw new Exception(label); results.Add("PASS " + label); }
        private static void Finish(List<string> results, bool passed)
        {
            Directory.CreateDirectory("Artifacts/Vision179");
            File.WriteAllLines("Artifacts/Vision179/keyboard-regression.txt", results);
            Debug.Log("VISION179_KEYBOARD_" + (passed ? "PASS" : "FAIL") + " checks=" + results.Count);
            EditorApplication.Exit(passed ? 0 : 1);
        }
    }
}
