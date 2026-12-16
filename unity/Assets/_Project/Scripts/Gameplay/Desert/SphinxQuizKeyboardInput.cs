using UnityEngine;
using UnityEngine.InputSystem;

namespace Noddsay.Desert
{
    [RequireComponent(typeof(SphinxQuizEncounter)), DisallowMultipleComponent]
    public sealed class SphinxQuizKeyboardInput : MonoBehaviour
    {
        [SerializeField] private Key firstO = Key.Q, firstX = Key.E;
        [SerializeField] private Key secondO = Key.O, secondX = Key.P;
        private SphinxQuizEncounter encounter;

        private void Awake()
        {
            encounter = GetComponent<SphinxQuizEncounter>();
            // Keep custom Inspector bindings, while giving the second team's default clone its own keys.
            if (encounter.FirstPlayerSlot == 3 && firstO == Key.Q && firstX == Key.E)
            { firstO = Key.T; firstX = Key.Y; }
            if (encounter.SecondPlayerSlot == 4 && secondO == Key.O && secondX == Key.P)
            { secondO = Key.I; secondX = Key.U; }
        }

        private void OnGUI()
        {
            var keyEvent = Event.current;
            if (keyEvent.type != EventType.KeyDown || encounter.State != SphinxQuizEncounter.QuizState.Answering) return;
            int requestId = encounter.RequestId;
            Send(keyEvent.keyCode, requestId, encounter.FirstPlayerSlot, firstO, firstX);
            Send(keyEvent.keyCode, requestId, encounter.SecondPlayerSlot, secondO, secondX);
        }

        private void Send(KeyCode key, int requestId, int slot, Key o, Key x)
        {
            bool circle = key.ToString() == o.ToString(), cross = key.ToString() == x.ToString();
            if (circle == cross) return;
            encounter.SubmitMotion(requestId, slot, circle ? "CIRCLE_O" : "ESCAPE_X");
        }

        public string Hint => $"{encounter.FirstPlayerSlot}P   O: {firstO} / X: {firstX}       ·       "
            + $"{encounter.SecondPlayerSlot}P   O: {secondO} / X: {secondX}";
    }
}
