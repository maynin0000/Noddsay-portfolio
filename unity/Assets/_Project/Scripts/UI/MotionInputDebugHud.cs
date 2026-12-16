using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.UI
{
    /// <summary>Small receiver-demo HUD; fake input is labelled explicitly.</summary>
    public sealed class MotionInputDebugHud : MonoBehaviour
    {
        public VisionInputRouter router;
        public KeyboardRowingBoat boat;
        private void OnGUI()
        {
            if (router == null) return;
            GUI.Box(new Rect(12, 12, 530, 176), "102 · IMotionSource receiver / FAKE keyboard input");
            GUI.Label(new Rect(24, 40, 500, 24), router.Source is FakeMotionSource fake ? fake.KeyboardSummary : "Live IMotionSource");
            for (int i = 0; i < 2; i++)
            {
                var p = router.Player(i);
                GUI.Label(new Rect(24, 67 + i * 24, 500, 24), p.Label + "  " + p.Tracking + "  Applied: " + router.DisplayedInput(p));
            }
            if (boat != null) GUI.Label(new Rect(24, 117, 500, 24), "Boat strokes L/R: " + boat.LeftStrokes + "/" + boat.RightStrokes + "   Speed: " + boat.Speed.ToString("0.00"));
            GUI.Label(new Rect(24, 145, 500, 24), "Real inference is not installed. Assign an IMotionSource component to the router later.");
        }
    }
}
