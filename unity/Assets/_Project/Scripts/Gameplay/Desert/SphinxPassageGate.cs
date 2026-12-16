using System.Collections.Generic;
using UnityEngine;

namespace Noddsay.Desert
{
    [DefaultExecutionOrder(-150), DisallowMultipleComponent]
    public sealed class SphinxPassageGate : MonoBehaviour
    {
        [SerializeField] private Transform movingRoot;
        [SerializeField] private SphinxQuizEncounter owningQuiz;
        public bool Accepts(SphinxQuizEncounter quiz) => owningQuiz == null || owningQuiz == quiz;
        public bool Blocks(DesertCarpetController carpet) => owningQuiz == null
            || owningQuiz.GetComponent<DesertCarpetController>() == carpet;
        [SerializeField, Min(.1f)] private float lowerSeconds = 1.1f;
        [SerializeField, Min(.1f)] private float riseSeconds = 1.1f;

        private sealed class Visit
        {
            public SphinxQuizEncounter Quiz;
            public float IncomingSide;
            public bool HasPermit;
        }

        private readonly List<Visit> visits = new List<Visit>();
        private readonly Collider[] occupants = new Collider[128];
        private Collider[] blockers;
        private bool[] originalEnabled;
        private Vector3 raisedPosition, occupancyCenter, occupancyExtents;
        private float sinkDepth;
        private bool initialized;

        public float LoweredFraction { get; private set; }
        public bool IsPassageOpen { get; private set; }
        public Bounds RaisedBounds { get; private set; }
        public float ClearDistance { get; private set; }
        public int PermitCount
        {
            get
            {
                int count = 0;
                foreach (Visit visit in visits)
                    if (IsValid(visit) && visit.HasPermit) count++;
                return count;
            }
        }
        public bool HasActiveQuestion
        {
            get
            {
                foreach (Visit visit in visits)
                    if (IsQuestion(visit)) return true;
                return false;
            }
        }

        private void Awake()
        {
            if (movingRoot == null) movingRoot = transform;
            raisedPosition = movingRoot.position;
            blockers = movingRoot.GetComponentsInChildren<Collider>(true);
            originalEnabled = new bool[blockers.Length];
            bool hasBounds = false;
            Bounds bounds = new Bounds(raisedPosition, Vector3.zero);
            float highestRenderedY = float.NegativeInfinity;
            foreach (Renderer renderer in movingRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (!hasBounds) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                hasBounds = true;
                highestRenderedY = Mathf.Max(highestRenderedY, renderer.bounds.max.y);
            }
            for (int i = 0; i < blockers.Length; i++)
            {
                Collider blocker = blockers[i];
                originalEnabled[i] = blocker.enabled;
                if (!blocker.enabled || !blocker.gameObject.activeInHierarchy || blocker.isTrigger) continue;
                if (!hasBounds) bounds = blocker.bounds;
                else bounds.Encapsulate(blocker.bounds);
                hasBounds = true;
            }
            RaisedBounds = bounds;
            float groundY = DesertOasisSurface.Height(DesertLoopCourse.SphinxDistance);
            sinkDepth = Mathf.Max(1f, (float.IsNegativeInfinity(highestRenderedY)
                ? bounds.max.y : highestRenderedY) - groundY + 1f);
            Vector3 forward = Vector3.ProjectOnPlane(
                DesertOasisSurface.Tangent(DesertLoopCourse.SphinxDistance), Vector3.up).normalized;
            Vector3 courseCenter = DesertOasisSurface.Position(DesertLoopCourse.SphinxDistance);
            ClearDistance = Mathf.Abs(forward.x) * bounds.extents.x
                + Mathf.Abs(forward.z) * bounds.extents.z
                + Mathf.Abs(Vector3.Dot(bounds.center - courseCenter, forward)) + 3.5f;
            occupancyCenter = new Vector3(bounds.center.x, groundY + 2f, bounds.center.z);
            occupancyExtents = new Vector3(bounds.extents.x + .5f, 3f, bounds.extents.z + .5f);
            initialized = true;
            if (owningQuiz != null)
                foreach (var carpet in Object.FindObjectsByType<DesertCarpetController>())
                    if (!Blocks(carpet))
                        foreach (var hull in carpet.GetComponentsInChildren<Collider>(true))
                            foreach (var blocker in blockers)
                                Physics.IgnoreCollision(hull, blocker);
        }

        public void Register(SphinxQuizEncounter quiz)
        {
            if (quiz == null || !Accepts(quiz) || !quiz.isActiveAndEnabled || quiz.Carpet == null) return;
            foreach (Visit visit in visits)
                if (visit.Quiz == quiz) return;
            visits.Add(new Visit
            {
                Quiz = quiz,
                IncomingSide = RelativeDistance(quiz.Carpet.CourseDistance) >= 0f ? 1f : -1f
            });
        }

        public void GrantPassage(SphinxQuizEncounter quiz)
        {
            if (quiz == null || !Accepts(quiz) || !quiz.isActiveAndEnabled
                || quiz.State != SphinxQuizEncounter.QuizState.Cleared) return;
            Register(quiz);
            foreach (Visit visit in visits)
                if (visit.Quiz == quiz) visit.HasPermit = true;
            if (!initialized) return;
            SetBlockers(false);
            if (!isActiveAndEnabled) LowerImmediately();
        }

        public void Withdraw(SphinxQuizEncounter quiz)
        {
            for (int i = visits.Count - 1; i >= 0; i--)
                if (visits[i].Quiz == quiz) visits.RemoveAt(i);
        }

        public void GetQuizLayout(SphinxQuizEncounter quiz, out int count, out int index)
        {
            count = index = 0;
            foreach (Visit visit in visits)
            {
                if (!IsQuestion(visit)) continue;
                count++;
                if (quiz != null && visit.Quiz.FirstPlayerSlot < quiz.FirstPlayerSlot) index++;
            }
            count = Mathf.Max(1, count);
            index = Mathf.Min(index, count - 1);
        }

        private void FixedUpdate()
        {
            PruneVisits();
            bool occupied = IsOccupied();
            bool lower = PermitCount > 0 || occupied;
            if (lower || LoweredFraction > 0f) SetBlockers(false);
            LoweredFraction = Mathf.MoveTowards(LoweredFraction, lower ? 1f : 0f,
                Time.fixedDeltaTime / Mathf.Max(.1f, lower ? lowerSeconds : riseSeconds));
            ApplyPosition();
            if (LoweredFraction == 0f && !occupied && !lower) SetBlockers(true);
        }

        private void PruneVisits()
        {
            for (int i = visits.Count - 1; i >= 0; i--)
            {
                Visit visit = visits[i];
                if (!IsValid(visit))
                {
                    visits.RemoveAt(i);
                    continue;
                }
                if (!visit.HasPermit) continue;
                float approachDelta = visit.IncomingSide * RelativeDistance(visit.Quiz.Carpet.CourseDistance);
                if (approachDelta < -ClearDistance) visits.RemoveAt(i);
                else if (approachDelta > 35f)
                {
                    visits.RemoveAt(i);
                }
            }
        }

        private bool IsOccupied()
        {
            int count = Physics.OverlapBoxNonAlloc(occupancyCenter, occupancyExtents, occupants,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            // A full buffer is uncertain; keeping the passage down is the safe outcome.
            if (count == occupants.Length) return true;
            for (int i = 0; i < count; i++)
            {
                Collider occupant = occupants[i];
                var carpet = occupant != null ? occupant.GetComponentInParent<DesertCarpetController>() : null;
                if (carpet != null && Blocks(carpet))
                    return true;
            }
            return false;
        }

        private void OnDisable()
        {
            if (!initialized || movingRoot == null) return;
            PruneVisits();
            // Keep valid permits across a gate toggle. Encounters withdraw their own visits on reset/disable.
            if (LoweredFraction > 0f || PermitCount > 0 || IsOccupied()) LowerImmediately();
        }

        private void LowerImmediately()
        {
            SetBlockers(false);
            LoweredFraction = 1f;
            ApplyPosition();
        }

        private void ApplyPosition()
        {
            movingRoot.position = raisedPosition - Vector3.up
                * (sinkDepth * Mathf.SmoothStep(0f, 1f, LoweredFraction));
        }

        private void SetBlockers(bool enable)
        {
            for (int i = 0; i < blockers.Length; i++)
                if (blockers[i] != null && !blockers[i].isTrigger)
                    blockers[i].enabled = enable && originalEnabled[i];
            IsPassageOpen = !enable;
        }

        private static bool IsValid(Visit visit) => visit.Quiz != null
            && visit.Quiz.isActiveAndEnabled && visit.Quiz.Carpet != null;

        private static bool IsQuestion(Visit visit) => IsValid(visit)
            && (visit.Quiz.State == SphinxQuizEncounter.QuizState.Answering
                || visit.Quiz.State == SphinxQuizEncounter.QuizState.Penalty);

        private static float RelativeDistance(float distance) => Mathf.Repeat(
            distance - DesertLoopCourse.SphinxDistance + DesertLoopCourse.Length * .5f,
            DesertLoopCourse.Length) - DesertLoopCourse.Length * .5f;
    }
}
