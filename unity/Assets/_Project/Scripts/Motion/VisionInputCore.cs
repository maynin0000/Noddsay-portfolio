using System;
using System.Collections.Generic;

namespace Noddsay.Motion
{
    /// <summary>Typed input routing; v0.1 has no transport or change-event silence timeout.</summary>
    public sealed class VisionInputCore : IDisposable
    {
        private sealed class Pending { public MotionRequest Request; public float Deadline; }
        /// <summary>A cancel this close to the deadline counts as a timeout: the lightning defence withdraws its request on the frame
        /// its defence time runs out, tens of ms before the window (11-10 live logs, S15P31A206-263).</summary>
        public const float CancelAsTimeoutSeconds = 0.25f;
        private readonly Func<float> clock;
        private readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();
        private int nextRequestId;
        public int AllocateRequestId()
        {
            do { nextRequestId = nextRequestId == int.MaxValue ? 1 : nextRequestId + 1; }
            while (pending.ContainsKey(nextRequestId));
            return nextRequestId;
        }
        public void ReleasePlayerInput(int player)
        {
            if (player >= 0 && player < Players.Length) Release(Players[player]);
        }
        public readonly VisionPlayerState[] Players = new VisionPlayerState[4];
        public IMotionSource Source { get; private set; }
        public RoundState Round { get; private set; } = RoundState.Ready;
        public float StrokeDisplaySeconds { get; set; } = .7f;
        public int PendingRequests => pending.Count;
        public MotionStatus Status => Source != null ? Source.Status : default;
        public event Action<VisionPlayerState, StrokeEvent> StrokeReceived;
        public event Action<VisionPlayerState, RowState> RowStateChanged;
        public event Action<VisionPlayerState> TrackingChanged;
        public event Action<GestureEvent> GestureReceived;
        /// <summary>Both rowers of a team showed the escape X without a request (sources implementing ITeamEscapeSource).</summary>
        public event Action<Team> TeamEscapeReceived;
        /// <summary>Both rowers of a team showed a standing team motion (the item use Eagle) without a request (sources implementing ITeamMotionSource).</summary>
        public event Action<Team, MotionCode> TeamMotionReceived;
        public event Action<int> RequestExpired;
        public event Action SourceChanged;
        /// <summary>
        /// Invalidates a presentation's pending-request snapshot. Read the latest state with
        /// CopyPendingRequestsTo; a source may complete a request synchronously before Request returns.
        /// Consumers should observe this event rather than issuing a second request for their guide UI.
        /// </summary>
        public event Action RequestsChanged;
        public event Action<MotionRequest> RequestStarted;
        public event Action<MotionRequest, string> RequestResolved;

        /// <summary>
        /// Replaces the caller-owned list with defensive snapshots of the currently pending requests.
        /// Neither the returned requests nor their motion-code arrays can modify input routing state.
        /// </summary>
        public void CopyPendingRequestsTo(List<MotionRequest> destination)
        {
            if (destination == null) throw new ArgumentNullException(nameof(destination));
            destination.Clear();
            foreach (var entry in pending.Values) destination.Add(Copy(entry.Request));
        }

        public VisionInputCore(Func<float> clock)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            for (int i = 0; i < Players.Length; i++) Players[i] = new VisionPlayerState(i);
        }

        public void SetSource(IMotionSource source)
        {
            if (ReferenceEquals(Source, source)) return;
            if (Source != null)
            {
                Source.StrokeDetected -= OnStroke;
                Source.RowStateChanged -= OnRow;
                Source.TrackingChanged -= OnTracking;
                Source.GestureDetected -= OnGesture;
                if (Source is ITeamEscapeSource oldEscape) oldEscape.TeamEscapeDetected -= OnTeamEscape;
                if (Source is ITeamMotionSource oldMotion) oldMotion.TeamMotionDetected -= OnTeamMotion;
                CancelAll();
                Source.SetRound(RoundState.End);
            }
            foreach (var p in Players) { Release(p); p.ResetSignal(); }
            Source = source;
            if (Source != null)
            {
                Source.StrokeDetected += OnStroke;
                Source.RowStateChanged += OnRow;
                Source.TrackingChanged += OnTracking;
                Source.GestureDetected += OnGesture;
                if (Source is ITeamEscapeSource newEscape) newEscape.TeamEscapeDetected += OnTeamEscape;
                if (Source is ITeamMotionSource newMotion) newMotion.TeamMotionDetected += OnTeamMotion;
                Source.SetRound(Round);
                PollTracking();
            }
            SourceChanged?.Invoke();
        }

        public void SetRound(RoundState state)
        {
            if (Round == state) return;
            CancelAll();
            foreach (var p in Players) Release(p);
            Round = state;
            Source?.SetRound(state);
        }

        public void Tick()
        {
            if (Source == null) return;
            PollTracking(); // TrackingChanged is change-only; a quiet player is not disconnected.
            var expired = new List<int>();
            foreach (var pair in pending) if (clock() > pair.Value.Deadline) expired.Add(pair.Key);
            foreach (int id in expired) { Resolve(id, "timedOut"); RequestExpired?.Invoke(id); }
        }

        private void PollTracking()
        {
            foreach (var p in Players)
            {
                var state = Source.GetTracking(p.PlayerSlot);
                if (state != p.Tracking) SetTracking(p, state, 0f);
                if (state != TrackingState.Tracked) Release(p);
            }
        }
        private VisionPlayerState Player(int slot) => slot >= 1 && slot <= 4 ? Players[slot - 1] : null;
        public bool IsRecognized(VisionPlayerState p) => Source != null && Source.GetTracking(p.PlayerSlot) == TrackingState.Tracked;
        public bool IsPlayerSignalLive(VisionPlayerState p) => Round == RoundState.Start && IsRecognized(p) && !IsRequested(p.PlayerSlot);

        private void OnStroke(StrokeEvent e)
        {
            if (e == null) return;
            var p = Player(e.playerSlot);
            if (p == null || !Enum.IsDefined(typeof(StrokeDirection), e.direction) || !IsPlayerSignalLive(p)) return;
            p.LastSequence = e.sequence; // Diagnostic only in v0.1.
            p.LastStrokeDirection = e.direction;
            p.LastStrokeAt = clock();
            p.StrokeCount++;
            StrokeReceived?.Invoke(p, e); // Do not replace capturedAtMs with the game frame's timestamp.
        }
        private void OnRow(RowStateEvent e)
        {
            if (e == null) return;
            var p = Player(e.playerSlot);
            if (p == null || !Enum.IsDefined(typeof(RowState), e.state)) return;
            if (e.state == RowState.None) { Release(p); return; }
            if (!IsPlayerSignalLive(p) || p.HeldRow == e.state) return;
            p.LastSequence = e.sequence;
            p.HeldRow = e.state;
            p.HeldRowSince = clock();
            RowStateChanged?.Invoke(p, e.state);
        }
        private void OnTracking(TrackingEvent e)
        {
            if (e == null) return;
            var p = Player(e.playerSlot);
            if (p != null) SetTracking(p, e.state, e.confidence01);
        }
        private void SetTracking(VisionPlayerState p, TrackingState state, float confidence)
        {
            p.Tracking = Enum.IsDefined(typeof(TrackingState), state) ? state : TrackingState.Lost;
            p.TrackingConfidence = confidence;
            p.TrackingUpdatedAt = clock();
            if (p.Tracking != TrackingState.Tracked) Release(p);
            TrackingChanged?.Invoke(p);
        }
        private void Release(VisionPlayerState p)
        {
            bool changed = p.HeldRow != RowState.None;
            p.HeldRow = RowState.None;
            p.SetApplied(AppliedInput.None, false, clock());
            if (changed) RowStateChanged?.Invoke(p, RowState.None);
        }

        public bool Request(MotionRequest request)
        {
            if (Source == null || Round != RoundState.Start || request == null || request.requestId <= 0 || request.windowMs <= 0
                || request.playerSlot < 0 || request.playerSlot > 4 || !Enum.IsDefined(typeof(Team), request.team)
                || request.motionCodes == null || request.motionCodes.Length == 0) return false;
            foreach (var code in request.motionCodes) if (!Enum.IsDefined(typeof(MotionCode), code)) return false;
            Cancel(request.requestId);
            var copy = Copy(request);
            pending.Add(copy.requestId, new Pending { Request = copy, Deadline = clock() + copy.windowMs / 1000f });
            RequestStarted?.Invoke(Copy(copy));
            foreach (var p in Players) if (Targets(copy, p.PlayerSlot)) Release(p);
            // Notify after dispatch: a source is allowed to answer synchronously, and gesture listeners
            // may issue the next request reentrantly. Observers always read the final pending state.
            try { Source.Request(Copy(copy)); }
            finally { RequestsChanged?.Invoke(); }
            return true;
        }
        private static MotionRequest Copy(MotionRequest r) => new MotionRequest { requestId = r.requestId, playerSlot = r.playerSlot,
            team = r.team, windowMs = r.windowMs, motionCodes = (MotionCode[])r.motionCodes.Clone() };
        public void Cancel(int requestId)
        {
            if (!pending.TryGetValue(requestId, out var current)) return;
            Resolve(requestId, clock() >= current.Deadline - CancelAsTimeoutSeconds ? "timedOut" : "cancelled");
        }
        private void Resolve(int requestId, string result)
        {
            if (!pending.TryGetValue(requestId, out var current)) return;
            pending.Remove(requestId);
            RequestResolved?.Invoke(Copy(current.Request), result);
            try { Source?.Cancel(requestId); }
            finally { RequestsChanged?.Invoke(); }
        }
        private void CancelAll() { foreach (int id in new List<int>(pending.Keys)) Cancel(id); }
        private bool IsRequested(int slot) { foreach (var p in pending.Values) if (Targets(p.Request, slot)) return true; return false; }
        /// <summary>Whether a request id is still pending here; false once it succeeded, expired, was cancelled or the source/round changed.</summary>
        public bool IsRequestPending(int requestId) => requestId > 0 && pending.ContainsKey(requestId);
        private static bool Targets(MotionRequest r, int slot) => r.playerSlot > 0 ? r.playerSlot == slot : (slot - 1) / 2 == (int)r.team;
        private void OnGesture(GestureEvent e)
        {
            if (e == null || !pending.TryGetValue(e.requestId, out var p)) return;
            if (clock() > p.Deadline) { Resolve(e.requestId, "timedOut"); RequestExpired?.Invoke(e.requestId); return; }
            var r = p.Request;
            if (e.playerSlot != r.playerSlot || (r.playerSlot == 0 && e.team != r.team) || Array.IndexOf(r.motionCodes, e.motionCode) < 0) return;
            Resolve(e.requestId, "recognized");
            GestureReceived?.Invoke(e);
        }
        private void OnTeamEscape(Team team)
        {
            if (Round == RoundState.Start && Enum.IsDefined(typeof(Team), team)) TeamEscapeReceived?.Invoke(team);
        }
        private void OnTeamMotion(Team team, MotionCode code)
        {
            if (Round == RoundState.Start && Enum.IsDefined(typeof(Team), team) && Enum.IsDefined(typeof(MotionCode), code)) TeamMotionReceived?.Invoke(team, code);
        }
        public void ReportApplied(int player, AppliedInput input, bool held) { if (player >= 0 && player < 4) Players[player].SetApplied(input, held, clock()); }
        public AppliedInput DisplayedInput(VisionPlayerState p) => p.DisplayedInput(clock(), StrokeDisplaySeconds);
        public void Dispose() => SetSource(null);
    }
}
