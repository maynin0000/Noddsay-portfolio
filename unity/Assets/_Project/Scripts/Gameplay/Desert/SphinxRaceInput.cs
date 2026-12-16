using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Desert
{
    [RequireComponent(typeof(SphinxQuizEncounter))]
    public sealed class SphinxRaceInput : MonoBehaviour
    {
        public VisionInputRouter router;
        private SphinxQuizEncounter quiz;
        private readonly int[] requests = new int[2];
        private void Awake() => quiz = GetComponent<SphinxQuizEncounter>();
        private void OnEnable()
        {
            quiz = GetComponent<SphinxQuizEncounter>();
            var keyboard = GetComponent<SphinxQuizKeyboardInput>();
            if (!keyboard) keyboard = gameObject.AddComponent<SphinxQuizKeyboardInput>();
            keyboard.enabled = true;
            quiz.AnswersRequested += Open;
            quiz.AnswersClosed += Close;
            if (router) router.GestureReceived += Answer;
        }
        private void OnDisable()
        {
            quiz.AnswersRequested -= Open;
            quiz.AnswersClosed -= Close;
            if (router) router.GestureReceived -= Answer;
            Cancel();
        }
        private void Open(SphinxQuizEncounter encounter, int id) { Cancel(); RequestMissing(); }
        private void Close(SphinxQuizEncounter encounter, int id) => Cancel();
        private void Cancel()
        {
            for (int side = 0; side < 2; side++)
            {
                if (router && requests[side] > 0) router.Cancel(requests[side]);
                requests[side] = 0;
            }
        }
        private void Update()
        {
            if (quiz.State == SphinxQuizEncounter.QuizState.Answering) RequestMissing();
        }
        private void RequestMissing()
        {
            if (!router || !router.HasSource || router.Round != RoundState.Start) return;
            for (int side = 0; side < 2; side++)
            {
                if ((side == 0 ? quiz.FirstAnswer : quiz.SecondAnswer).HasValue) continue;
                if (requests[side] > 0 && router.IsRequestPending(requests[side])) continue;
                int slot = side == 0 ? quiz.FirstPlayerSlot : quiz.SecondPlayerSlot;
                int id = router.AllocateRequestId();
                if (router.Request(new MotionRequest { requestId = id, playerSlot = slot, team = (Team)((slot - 1) / 2),
                    motionCodes = new[] { MotionCode.CircleO, MotionCode.EscapeX }, windowMs = 15000 })) requests[side] = id;
            }
        }
        private void Answer(GestureEvent answer)
        {
            for (int side = 0; side < 2; side++)
            {
                if (requests[side] <= 0 || answer.requestId != requests[side]) continue;
                requests[side] = 0;
                quiz.SubmitMotion(quiz.RequestId, side == 0 ? quiz.FirstPlayerSlot : quiz.SecondPlayerSlot,
                    answer.motionCode == MotionCode.CircleO ? "CIRCLE_O" : answer.motionCode == MotionCode.EscapeX ? "ESCAPE_X" : "");
                break;
            }
        }
    }
}
