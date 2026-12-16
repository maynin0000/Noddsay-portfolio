using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.Motion
{
    [CreateAssetMenu(menuName = "noddsay/Motion Keyboard Bindings")]
    public sealed class MotionKeyboardBindings : ScriptableObject
    {
        [Serializable]
        public sealed class PlayerKeys
        {
            public int playerSlot;
            public Key forward, backward, heldRow, tracking, gesture;
            [Tooltip("Lean left / right (the dodge motion). Works at any time; answers a pending dodge request in that direction.")]
            public Key dodgeLeft, dodgeRight;
        }
        public PlayerKeys[] players = Array.Empty<PlayerKeys>();
        private bool checkedBindings, valid;
        public bool IsValid
        {
            get { if (!checkedBindings) { valid = Validate(out _); checkedBindings = true; } return valid; }
        }
        private void OnValidate() => checkedBindings = false;

        public bool Validate(out string error)
        {
            var slots = new HashSet<int>();
            var keys = new HashSet<Key>();
            if (players == null || players.Length != VisionPlayerState.PlayerCount)
            { error = "Assign one key row for each player slot."; return false; }
            foreach (var row in players)
            {
                if (row == null || row.playerSlot < 1 || row.playerSlot > VisionPlayerState.PlayerCount || !slots.Add(row.playerSlot))
                { error = "Player slots must be valid and unique."; return false; }
                foreach (var key in new[] { row.forward, row.backward, row.heldRow, row.tracking, row.gesture, row.dodgeLeft, row.dodgeRight })
                    if (!Enum.IsDefined(typeof(Key), key) || (key != Key.None && !keys.Add(key)))
                    { error = "Keys must be valid and must not overlap between players/actions."; return false; }
            }
            error = null; return true;
        }

        public string GestureLabel(int playerSlot)
        {
            if (!IsValid) return "—";
            foreach (var row in players) if (row != null && row.playerSlot == playerSlot) return Label(row.gesture);
            return "—";
        }
        public string Summary()
        {
            if (!IsValid) return "키 설정 오류: 자리/중복 키를 확인하세요";
            var parts = new List<string>();
            foreach (var row in players)
                if (row != null) parts.Add(row.playerSlot + "P " + Label(row.forward) + "/" + Label(row.backward)
                    + " 유지:" + Label(row.heldRow) + " 인식:" + Label(row.tracking) + " 모션:" + Label(row.gesture)
                    + " 피하기:" + Label(row.dodgeLeft) + "/" + Label(row.dodgeRight));
            return string.Join(" | ", parts);
        }
        private static string Label(Key key) => key == Key.None ? "—" : Keyboard.current != null ? Keyboard.current[key].displayName : key.ToString();
    }
}
