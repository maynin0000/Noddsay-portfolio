using System.Collections.Generic;
using Noddsay.Gameplay;
using Noddsay.Motion;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>
    /// A read-only presenter of the same requests used by camera/keyboard recognition.
    /// It lives outside camera cards so a real feed cannot hide the guidance.
    /// Item use: when a team receives an item the use motion is shown once as a display-only hint. The use motion itself is standing
    /// (S15P31A206-250): nothing is requested, recognition does not depend on this hint and rowing stays live.
    /// </summary>
    public sealed class RaceMotionGuideOverlay : MonoBehaviour
    {
        public MotionGuideCatalog catalog;
        public MotionGuideTeamView[] teams = new MotionGuideTeamView[VisionInputRouter.TeamCount];
        [Tooltip("Seconds the use-motion hint stays up after a team receives an item.")]
        public float itemHintSeconds = 2.5f;
        private VisionInputRouter router;
        private RaceSession race;
        private RaceStageRoot stageRoot;
        private readonly float[] hintUntil = new float[VisionInputRouter.TeamCount], awardSeen = new float[VisionInputRouter.TeamCount];
        private readonly bool[] hintArmed = new bool[VisionInputRouter.TeamCount];
        /// <summary>Whether the guide of a team is the display-only use-motion hint of a pickup right now.</summary>
        public bool IsShowingItemHint(int team) => team >= 0 && team < hintUntil.Length && Time.time < hintUntil[team];
        private bool listening, dirty = true;
        private readonly List<MotionRequest> requests = new List<MotionRequest>();
        private readonly MotionCode?[] current = new MotionCode?[VisionInputRouter.TeamCount];
        private readonly int[] completed = new int[VisionInputRouter.TeamCount];
        private readonly HashSet<int>[] displayedRequests = { new HashSet<int>(), new HashSet<int>() };

        public void Bind(RaceStageRoot stage)
        {
            Detach();
            router = stage ? stage.Router : null; race = stage ? stage.Race : null; stageRoot = stage;
            Clear();
            if (isActiveAndEnabled) Attach();
        }
        private void OnEnable() { Clear(); Attach(); }
        private void OnDisable() { Detach(); Clear(); }
        private void Attach()
        {
            if (listening || !router) return;
            router.RequestsChanged += Invalidate;
            router.GestureReceived += OnGesture;
            listening = true; dirty = true;
        }
        private void Detach()
        {
            if (listening && router)
            {
                router.RequestsChanged -= Invalidate;
                router.GestureReceived -= OnGesture;
            }
            listening = false;
        }
        private void Invalidate() => dirty = true;
        private void Clear()
        {
            requests.Clear(); dirty = true;
            for (int team = 0; team < current.Length; team++)
            {
                current[team] = null; completed[team] = 0; hintUntil[team] = 0f; hintArmed[team] = false;
                var inventory = stageRoot ? stageRoot.Inventory(team) : null;
                awardSeen[team] = inventory ? inventory.LastAwardedAt : 0f; // items received before this point are not announced again
                displayedRequests[team].Clear();
                if (teams != null && team < teams.Length && teams[team]) teams[team].HideImmediate();
            }
        }
        private void OnGesture(GestureEvent e)
        {
            if (e == null) return;
            int team = e.playerSlot > 0 ? (e.playerSlot - 1) / 2 : (int)e.team;
            if (team >= 0 && team < current.Length && current[team] == e.motionCode)
                completed[team] |= e.playerSlot == 0 ? 3 : 1 << ((e.playerSlot - 1) % 2);
            dirty = true;
        }

        private void LateUpdate()
        {
            if (!router || !race || !race.IsRacing || router.Round != RoundState.Start || !catalog)
            { Clear(); return; }
            if (dirty) { dirty = false; router.CopyPendingRequestsTo(requests); }
            for (int team = 0; team < teams.Length; team++)
            {
                var view = teams[team];
                if (!view) continue;
                MotionGuideCatalog.Entry chosen = null;
                int oldestId = int.MaxValue;
                var items = stageRoot ? stageRoot.Items : null;
                foreach (var request in requests)
                {
                    if (!Targets(request, team)) continue;
                    // Choice encounters (for example O/X) present both alternatives in their own UI.
                    // Showing only the highest-priority alternative would suggest a single required answer.
                    if (request.motionCodes.Length != 1) continue;
                    foreach (var code in request.motionCodes)
                    {
                        if (!catalog.TryGet(code, out var candidate)) continue;
                        if (chosen == null || candidate.priority > chosen.priority || candidate.priority == chosen.priority && request.requestId < oldestId)
                        { chosen = candidate; oldestId = request.requestId; }
                    }
                }
                // Checked every frame: a pickup during another prompt is remembered and its hint runs once that prompt is gone.
                bool hinting = ItemHint(team, items, chosen == null, out var hint);
                if (chosen == null && race.FinishTime(team) < 0 && hinting)
                {
                    bool fresh = current[team] != hint.motion || displayedRequests[team].Count > 0;
                    current[team] = hint.motion; completed[team] = 0; displayedRequests[team].Clear();
                    int seen = 0;
                    for (int side = 0; side < 2; side++) if (router.IsRecognized(router.Player(team * 2 + side))) seen |= 1 << side;
                    view.Present(team, hint, 3, 0, seen, fresh);
                    continue;
                }
                if (chosen == null || race.FinishTime(team) >= 0)
                { current[team] = null; completed[team] = 0; displayedRequests[team].Clear(); view.Hide(); continue; }
                bool continuesRequest = false;
                foreach (var request in requests)
                    if (Targets(request, team) && System.Array.IndexOf(request.motionCodes, chosen.motion) >= 0
                        && displayedRequests[team].Contains(request.requestId)) continuesRequest = true;
                // Reusing the same motion name is not the same encounter. A same-frame cancellation
                // followed by a fresh request must not inherit a former player's completion badge.
                bool restartAnimation = current[team] != chosen.motion || !continuesRequest;
                if (restartAnimation) { current[team] = chosen.motion; completed[team] = 0; }
                displayedRequests[team].Clear();
                int pending = 0, tracked = 0;
                foreach (var request in requests)
                {
                    if (!Targets(request, team) || System.Array.IndexOf(request.motionCodes, chosen.motion) < 0) continue;
                    displayedRequests[team].Add(request.requestId);
                    pending |= request.playerSlot == 0 ? 3 : 1 << ((request.playerSlot - 1) % 2);
                }
                for (int side = 0; side < 2; side++) if (router.IsRecognized(router.Player(team * 2 + side))) tracked |= 1 << side;
                completed[team] &= ~pending; // a repeated clap is a new request, not a completed slot
                view.Present(team, chosen, pending, completed[team], tracked, restartAnimation);
            }
        }

        /// <summary>
        /// The use-motion hint of a team: a new item in its inventory arms it; it starts once no other prompt is shown
        /// (<paramref name="free"/>) and runs for <see cref="itemHintSeconds"/>.
        /// </summary>
        private bool ItemHint(int team, RaceItemEffects items, bool free, out MotionGuideCatalog.Entry entry)
        {
            entry = null;
            var inventory = stageRoot ? stageRoot.Inventory(team) : null;
            if (inventory && inventory.LastAwardedAt > awardSeen[team])
            {
                awardSeen[team] = inventory.LastAwardedAt;
                hintArmed[team] = true;
            }
            if (hintArmed[team] && free)
            {
                hintArmed[team] = false;
                if (inventory && inventory.Count > 0) hintUntil[team] = Time.time + itemHintSeconds; // an item spent meanwhile needs no hint
            }
            if (Time.time >= hintUntil[team] || !items || items.Rules == null) return false;
            return catalog.TryGet(items.Rules.ItemUseMotion, out entry);
        }

        private static bool Targets(MotionRequest request, int team) => request.playerSlot > 0
            ? (request.playerSlot - 1) / 2 == team : (int)request.team == team;
    }
}
