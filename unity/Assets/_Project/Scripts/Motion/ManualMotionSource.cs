using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    /// <summary>Deterministic substitute for unfinished inference, shared by FakeMotionSource and tests.</summary>
    public sealed class ManualMotionSource : IMotionSource, ITeamEscapeSource, ITeamMotionSource
    {
        private readonly Func<long> captureClock;
        private readonly TrackingState[] tracking = { TrackingState.Lost, TrackingState.Lost, TrackingState.Lost, TrackingState.Lost };
        private readonly Dictionary<int, MotionRequest> requests = new Dictionary<int, MotionRequest>();
        private readonly Dictionary<int, Dictionary<MotionCode, int>> teamGestureProgress = new Dictionary<int, Dictionary<MotionCode, int>>();
        private readonly RowState[] rows = new RowState[4];
        private readonly long[] escapeSeenAt = { long.MinValue, long.MinValue, long.MinValue, long.MinValue };
        private readonly long[] eagleSeenAt = { long.MinValue, long.MinValue, long.MinValue, long.MinValue };
        private long sequence;
        public RoundState Round { get; private set; } = RoundState.Ready;
        public event Action<StrokeEvent> StrokeDetected;
        public event Action<RowStateEvent> RowStateChanged;
        public event Action<GestureEvent> GestureDetected;
        public event Action<TrackingEvent> TrackingChanged;
        public event Action<Team> TeamEscapeDetected;
        public event Action<Team, MotionCode> TeamMotionDetected;
        public MotionStatus Status { get { int n = 0; foreach (var t in tracking) if (t == TrackingState.Tracked) n++; return new MotionStatus(0, n, 0); } }
        public ManualMotionSource(Func<long> captureClock) { this.captureClock = captureClock ?? throw new ArgumentNullException(nameof(captureClock)); }
        public TrackingState GetTracking(int slot) => slot >= 1 && slot <= 4 ? tracking[slot - 1] : TrackingState.Lost;
        public void SetTracking(int slot, TrackingState state)
        {
            if (slot < 1 || slot > 4 || tracking[slot - 1] == state) return;
            tracking[slot - 1] = state;
            if (state != TrackingState.Tracked)
            {
                Row(slot, RowState.None);
                escapeSeenAt[slot - 1] = eagleSeenAt[slot - 1] = long.MinValue;
                foreach (var r in requests.Values)
                    if (r.playerSlot == 0 && (slot - 1) / 2 == (int)r.team) teamGestureProgress.Remove(r.requestId);
            }
            TrackingChanged?.Invoke(new TrackingEvent { playerSlot = slot, state = state, confidence01 = state == TrackingState.Tracked ? 1 : 0, capturedAtMs = captureClock() });
        }
        private bool CanRow(int slot)
        {
            if (Round != RoundState.Start || GetTracking(slot) != TrackingState.Tracked) return false;
            foreach (var r in requests.Values) if (r.playerSlot > 0 ? r.playerSlot == slot : (slot - 1) / 2 == (int)r.team) return false;
            return true;
        }
        public void Stroke(int slot, StrokeDirection direction = StrokeDirection.Forward)
        {
            if (!CanRow(slot)) return;
            StrokeDetected?.Invoke(new StrokeEvent { playerSlot = slot, direction = direction, confidence01 = 1, intensity01 = 1, capturedAtMs = captureClock(), sequence = ++sequence });
        }
        public void Row(int slot, RowState state)
        {
            if (slot < 1 || slot > 4 || (state != RowState.None && !CanRow(slot)) || rows[slot - 1] == state) return;
            rows[slot - 1] = state;
            RowStateChanged?.Invoke(new RowStateEvent { playerSlot = slot, state = state, capturedAtMs = captureClock(), sequence = ++sequence });
        }
        public RowState GetRow(int slot) => slot >= 1 && slot <= 4 ? rows[slot - 1] : RowState.None;
        public void Request(MotionRequest request)
        {
            requests[request.requestId] = request;
            teamGestureProgress.Remove(request.requestId);
            for (int slot = 1; slot <= 4; slot++) if (request.playerSlot > 0 ? request.playerSlot == slot : (slot - 1) / 2 == (int)request.team) Row(slot, RowState.None);
        }
        public void Cancel(int requestId) { requests.Remove(requestId); teamGestureProgress.Remove(requestId); }
        public void SetRound(RoundState state)
        {
            Round = state;
            if (state == RoundState.Start) return;
            requests.Clear();
            teamGestureProgress.Clear();
            for (int i = 0; i < escapeSeenAt.Length; i++) escapeSeenAt[i] = eagleSeenAt[i] = long.MinValue;
            for (int slot = 1; slot <= 4; slot++) Row(slot, RowState.None);
        }
        public void DetectFirstRequestedGesture()
        {
            foreach (var r in requests.Values)
            {
                var e = new GestureEvent { requestId = r.requestId, playerSlot = r.playerSlot, team = r.team, motionCode = r.motionCodes[0], confidence01 = 1, capturedAtMs = captureClock(), sequence = ++sequence };
                Cancel(r.requestId);
                GestureDetected?.Invoke(e);
                return;
            }
        }

        /// <summary>
        /// What a dev gesture key should answer for a seat: <paramref name="preferred"/> when a pending request for that seat
        /// (or its team) accepts it, otherwise the first code of such a request; null when nothing is asked of the seat.
        /// </summary>
        public MotionCode? RequestedCode(int playerSlot, MotionCode preferred)
        {
            if (playerSlot < 1 || playerSlot > VisionPlayerState.PlayerCount) return null;
            int playersPerTeam = VisionPlayerState.PlayerCount / VisionPlayerState.TeamCount;
            MotionCode? fallback = null;
            foreach (var r in requests.Values)
            {
                if (r.motionCodes == null || r.motionCodes.Length == 0) continue;
                bool targets = r.playerSlot > 0 ? r.playerSlot == playerSlot : (int)r.team == (playerSlot - 1) / playersPerTeam;
                if (!targets) continue;
                if (Array.IndexOf(r.motionCodes, preferred) >= 0) return preferred;
                if (!fallback.HasValue) fallback = r.motionCodes[0];
            }
            return fallback;
        }

        /// <summary>Simulates one person's classified motion. Team requests need both people to enter the same motion.</summary>
        public int DetectGesture(int playerSlot, MotionCode motionCode)
        {
            if (Round != RoundState.Start || playerSlot < 1 || playerSlot > 4 || GetTracking(playerSlot) != TrackingState.Tracked
                || !Enum.IsDefined(typeof(MotionCode), motionCode)) return 0;
            int completed = 0;
            Team team = (Team)((playerSlot - 1) / 2);
            // An X that a pending request accepts (the sphinx quiz answer) answers that request, not the standing team escape.
            bool requestedX = motionCode == MotionCode.EscapeX && RequestedCode(playerSlot, MotionCode.EscapeX) == MotionCode.EscapeX;
            // The standing Eagle (item use) does not count while any request targets the seat, like the camera (S15P31A206-250).
            bool askedEagle = motionCode == MotionCode.Eagle && RequestedCode(playerSlot, MotionCode.Eagle).HasValue;
            // Gesture callbacks can cancel requests; iterate a snapshot and recheck each ID.
            foreach (var request in new List<MotionRequest>(requests.Values))
            {
                if (!requests.TryGetValue(request.requestId, out var r) || r.playerSlot < 0 || r.playerSlot > 4
                    || r.motionCodes == null || Array.IndexOf(r.motionCodes, motionCode) < 0) continue;
                if (r.playerSlot > 0)
                {
                    if (r.playerSlot != playerSlot) continue;
                }
                else
                {
                    if (r.team != team || GetTracking((int)team * 2 + 1) != TrackingState.Tracked
                        || GetTracking((int)team * 2 + 2) != TrackingState.Tracked) continue;
                    if (!teamGestureProgress.TryGetValue(r.requestId, out var progress))
                        teamGestureProgress.Add(r.requestId, progress = new Dictionary<MotionCode, int>());
                    progress.TryGetValue(motionCode, out int mask);
                    mask |= 1 << ((playerSlot - 1) % 2);
                    progress[motionCode] = mask;
                    if (mask != 3) continue;
                }
                Cancel(r.requestId);
                completed++;
                GestureDetected?.Invoke(new GestureEvent
                {
                    requestId = r.requestId, playerSlot = r.playerSlot, team = team, motionCode = motionCode,
                    confidence01 = 1, capturedAtMs = captureClock(), sequence = ++sequence
                });
            }
            if (motionCode == MotionCode.EscapeX && !requestedX && StandingEscape(playerSlot)) completed++;
            if (motionCode == MotionCode.Eagle && !askedEagle && StandingTeamMotion(playerSlot, motionCode, eagleSeenAt)) completed++;
            return completed;
        }

        /// <summary>
        /// Standing team motion without a request (S15P31A206-250, the item use Eagle): both rowers of a team within
        /// TeamMotion.WindowMs raise TeamMotionDetected once; each key press counts toward one team motion only.
        /// </summary>
        private bool StandingTeamMotion(int playerSlot, MotionCode code, long[] seenAt)
        {
            long now = captureClock();
            int partner = playerSlot % 2 == 1 ? playerSlot + 1 : playerSlot - 1;
            seenAt[playerSlot - 1] = now;
            if (GetTracking(partner) != TrackingState.Tracked || seenAt[partner - 1] == long.MinValue
                || now - seenAt[partner - 1] > TeamMotion.WindowMs) return false;
            seenAt[playerSlot - 1] = seenAt[partner - 1] = long.MinValue;
            TeamMotionDetected?.Invoke((Team)((playerSlot - 1) / 2), code);
            return true;
        }

        /// <summary>
        /// Escape X without a request (S15P31A206-220): both rowers of a team within TeamEscape.WindowMs raise
        /// TeamEscapeDetected once; each X counts toward one team escape only.
        /// </summary>
        private bool StandingEscape(int playerSlot)
        {
            long now = captureClock();
            int partner = playerSlot % 2 == 1 ? playerSlot + 1 : playerSlot - 1;
            escapeSeenAt[playerSlot - 1] = now;
            if (GetTracking(partner) != TrackingState.Tracked || escapeSeenAt[partner - 1] == long.MinValue
                || now - escapeSeenAt[partner - 1] > TeamEscape.WindowMs) return false;
            escapeSeenAt[playerSlot - 1] = escapeSeenAt[partner - 1] = long.MinValue;
            TeamEscapeDetected?.Invoke((Team)((playerSlot - 1) / 2));
            return true;
        }
    }
}
