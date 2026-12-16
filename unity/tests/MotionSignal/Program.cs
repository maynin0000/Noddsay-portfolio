using System;
using System.Collections.Generic;
using Noddsay.Gameplay;
using Noddsay.Motion;

internal static class Program
{
    private sealed class Probe : IMotionSource
    {
        public readonly TrackingState[] Seats = { TrackingState.Tracked, TrackingState.Tracked, TrackingState.Tracked, TrackingState.Tracked };
        public event Action<StrokeEvent> StrokeDetected;
        public event Action<RowStateEvent> RowStateChanged;
        public event Action<GestureEvent> GestureDetected;
        public event Action<TrackingEvent> TrackingChanged;
        public MotionRequest LastRequest;
        public readonly List<int> Cancelled = new List<int>();
        public RoundState Round;
        public MotionStatus Status => new MotionStatus(30, 4, 18);
        public TrackingState GetTracking(int slot) => Seats[slot - 1];
        public void Request(MotionRequest r) => LastRequest = r;
        public void Cancel(int id) => Cancelled.Add(id);
        public void SetRound(RoundState state) => Round = state;
        public void Stroke(int slot, StrokeDirection direction = StrokeDirection.Forward, long seq = 1) => StrokeDetected?.Invoke(new StrokeEvent { playerSlot = slot, direction = direction, capturedAtMs = 12345, sequence = seq });
        public void Row(int slot, RowState state) => RowStateChanged?.Invoke(new RowStateEvent { playerSlot = slot, state = state });
        public void Track(int slot, TrackingState state) { Seats[slot - 1] = state; TrackingChanged?.Invoke(new TrackingEvent { playerSlot = slot, state = state }); }
        public void Gesture(int id, MotionCode code, int slot = 1, Team team = Team.A) => GestureDetected?.Invoke(new GestureEvent { requestId = id, motionCode = code, playerSlot = slot, team = team });
    }
    private static int checks, failures;
    private static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
    private static MotionRequest Request(int id, int slot = 1, Team team = Team.A, int ms = 3000) => new MotionRequest { requestId = id, playerSlot = slot, team = team, windowMs = ms, motionCodes = new[] { MotionCode.Bow, MotionCode.DodgeLeft } };
    private static void RequestTelemetry()
    {
        float now=0;var source=new Probe();using var core=new VisionInputCore(()=>now);
        core.SetRound(RoundState.Start);core.SetSource(source);var events=new List<string>();
        core.RequestStarted+=r=>events.Add("start:"+r.requestId);
        core.RequestResolved+=(r,result)=>events.Add(result+":"+r.requestId);
        core.Request(Request(1));source.Gesture(1,MotionCode.Bow);source.Gesture(1,MotionCode.Bow);
        core.Request(Request(2,ms:500));now=1;core.Tick();core.Tick();
        core.Request(Request(3));core.Cancel(3);core.Cancel(3);
        Check(string.Join(",",events)=="start:1,recognized:1,start:2,timedOut:2,start:3,cancelled:3","motion telemetry resolves each request exactly once with correct outcome");
        core.Request(Request(4));core.SetRound(RoundState.End);
        Check(events[events.Count-1]=="cancelled:4","round transition cancels pending request without counting failure");
        now=10;core.SetRound(RoundState.Start);core.Request(Request(5,ms:5000));now=14.9f;core.Cancel(5);core.Request(Request(6,ms:5000));now=15.9f;core.Cancel(6);
        Check(events[events.Count-3]=="timedOut:5"&&events[events.Count-1]=="cancelled:6","a request withdrawn within 0.25 s of its deadline (lightning defence ends) is a timeout, an earlier one a cancel");
    }
    private static int Main()
    {
        try { RequestTelemetry(); Router(); Requests(); Fake(); ReleaseSeat(); SimulatedGestures(); Outcome(); Crocodile(); DevGestureRouting(); Stuns(); Lightning(); CameraCrocodileChecks.Run(Check); CameraDodgeChecks.Run(Check); CameraEagleChecks.Run(Check); CameraReplayChecks.Run(Check); CameraShadowChecks.Run(Check); DetectionPickerChecks.Run(Check); SeatOwnerChecks.Run(Check); MoveRulesChecks.Run(Check); CameraTrackingChecks.Run(Check); RowingCueChecks.Run(Check); RowingWindowChecks.Run(Check); CameraResolutionChecks.Run(Check); PerfLevelChecks.Run(Check); CameraLogLineChecks.Run(Check); }
        catch (Exception e) { failures++; Console.WriteLine("FAIL unhandled " + e); }
        Console.WriteLine($"COMPLETE: {checks} checks, {failures} failures");
        return failures == 0 ? 0 : 1;
    }
    private static void Crocodile()
    {
        var c = new CrocodileChallenge(3);
        Check(c.Required == 3 && c.State(0) == CrocodileTeamState.Idle && !c.IsHeld(1) && c.Claps(0) == 0, "fresh challenge: both teams idle with no claps");
        Check(new CrocodileChallenge(0).Required == 1, "required claps never drop below one");
        Check(c.Hold(0) && !c.Hold(0) && c.IsHeld(0) && c.State(1) == CrocodileTeamState.Idle, "holding a team once leaves the other team idle");
        Check(c.NeedsRequest(0, 0) && c.NeedsRequest(0, 1) && !c.NeedsRequest(1, 0), "a held team needs one request per seat");
        c.SetRequest(0, 0, 11); c.SetRequest(0, 1, 12);
        Check(!c.NeedsRequest(0, 0) && c.Request(0, 1) == 12, "pending requests are remembered per seat");
        Check(c.Accept(11, MotionCode.Bow, 1) == -1 && c.Claps(0) == 0 && c.Request(0, 0) == 11, "another motion code does not count and keeps the request");
        Check(c.Accept(11, MotionCode.CrocClap, 2) == -1 && c.Request(0, 0) == 11, "a result from the wrong seat is refused");
        Check(c.Accept(99, MotionCode.CrocClap, 1) == -1 && c.Accept(0, MotionCode.CrocClap, 1) == -1, "unknown or empty request ids never count");
        Check(c.Accept(11, MotionCode.CrocClap, 1) == 0 && c.Claps(0) == 1 && c.Request(0, 0) == 0 && c.NeedsRequest(0, 0), "an accepted clap counts once and frees the seat for the next request");
        Check(c.Accept(11, MotionCode.CrocClap, 1) == -1 && c.Claps(0) == 1, "a duplicate result for a consumed request is ignored");
        Check(c.Expire(12, out int team, out int seat) && team == 0 && seat == 1 && c.NeedsRequest(0, 1) && !c.Expire(12, out _, out _), "an expired request frees its seat exactly once");
        c.SetRequest(0, 0, 13); c.SetRequest(0, 1, 14);
        Check(c.Accept(14, MotionCode.CrocClap, 2) == 0 && !c.IsComplete(0) && c.Accept(13, MotionCode.CrocClap, 1) == 0 && c.IsComplete(0) && !c.NeedsRequest(0, 0) && !c.NeedsRequest(0, 1), "claps of both seats add up to the team total and stop the requests");
        Check(c.Release(0) && c.State(0) == CrocodileTeamState.Escaped && !c.Release(0) && !c.Hold(0), "an escaped team is neither released twice nor caught again");
        c.Hold(1); c.SetRequest(1, 0, 21); c.SetRequest(1, 1, 22);
        Check(c.Accept(21, MotionCode.CrocClap, 3) == 1 && c.Claps(1) == 1 && c.State(0) == CrocodileTeamState.Escaped && c.Claps(0) == 3, "team B progresses on its own slots without touching team A");
        Check(c.Accept(22, MotionCode.CrocClap, 1) == -1 && c.Request(1, 1) == 22, "team A's seat cannot answer team B's request");
        Check(CrocodileChallenge.SeatSlot(0, 0) == 1 && CrocodileChallenge.SeatSlot(0, 1) == 2 && CrocodileChallenge.SeatSlot(1, 0) == 3 && CrocodileChallenge.SeatSlot(1, 1) == 4, "seat slots follow the contract (1P-2P team A, 3P-4P team B)");
        c.Reset(1);
        Check(c.State(1) == CrocodileTeamState.Idle && c.Claps(1) == 0 && c.Request(1, 0) == 0 && c.State(0) == CrocodileTeamState.Escaped, "resetting one team clears its state, claps and requests only");
        c.ResetAll();
        Check(c.State(0) == CrocodileTeamState.Idle && c.State(1) == CrocodileTeamState.Idle, "reset all returns both teams to idle");
        Check(c.State(5) == CrocodileTeamState.Idle && !c.Hold(-1) && !c.Hold(2) && c.Request(0, 7) == 0 && c.Accept(1, MotionCode.CrocClap, 9) == -1, "invalid teams, seats and slots are ignored");
        c.Required = 2; c.Hold(0); c.SetRequest(0, 0, 31); c.SetRequest(0, 1, 32);
        Check(c.Accept(31, MotionCode.CrocClap, 1) == 0 && c.Accept(32, MotionCode.CrocClap, 2) == 0 && c.IsComplete(0), "the required count is a tunable, not a constant");
    }
    private static void Stuns()
    {
        var s = new TimedStunSources(2);
        const int siren = 0, arrow = 1;
        Check(s.Count == 2 && s.Remaining(0) == 0 && !s.IsActive(siren, 0) && new TimedStunSources(0).Count == 1, "fresh stun sources: nothing runs, at least one source");
        Check(s.Apply(siren, 3f) && s.IsActive(siren, 2.9f) && !s.IsActive(siren, 3f) && Math.Abs(s.Remaining(1f) - 2f) < 1e-5f, "a siren stun runs until its end time");
        Check(!s.Apply(siren, 2f) && Math.Abs(s.RemainingOf(siren, 0) - 3f) < 1e-5f, "a shorter hit of the same source never cuts the longer one short");
        Check(s.Apply(siren, 4f) && Math.Abs(s.RemainingOf(siren, 0) - 4f) < 1e-5f, "a longer hit extends the source");
        Check(s.Apply(arrow, 10f) && Math.Abs(s.Remaining(0) - 10f) < 1e-5f && s.IsActive(siren, 3.5f) && s.IsActive(arrow, 9f), "a second source runs beside the first; the boat is stunned until the last one ends");
        s.Clear(arrow);
        Check(!s.IsActive(arrow, 0) && s.IsActive(siren, 3.5f) && Math.Abs(s.Remaining(0) - 4f) < 1e-5f, "clearing the arrow leaves the siren stun exactly as it was");
        Check(!s.Apply(5, 1f) && !s.Apply(-1, 1f) && !s.IsActive(5, 0) && s.RemainingOf(7, 0) == 0 && !s.Apply(siren, float.NaN), "invalid sources and NaN are ignored");
        Check(s.Apply(arrow, float.PositiveInfinity) && s.IsActive(arrow, 1e9f) && float.IsPositiveInfinity(s.Remaining(0)), "an open-ended hit (until released) is accepted");
        s.ClearAll();
        Check(s.Remaining(0) == 0 && !s.IsActive(siren, 0) && !s.IsActive(arrow, 0), "clear all ends every source");
    }
    private static void Lightning()
    {
        var allowed = new[] { MotionCode.Hula, MotionCode.Surprise, MotionCode.Patmat, MotionCode.Fusion, MotionCode.Tada };
        var d = new LightningDefense();
        Check(!d.IsStruck(0) && !d.IsStruck(1) && !d.AnyStruck && d.Request(0) == 0 && !d.NeedsRequest(0), "fresh defence: nobody struck, nothing requested");
        Check(d.Strike(1) && !d.Strike(1) && d.IsStruck(1) && !d.IsStruck(0) && d.AnyStruck && d.NeedsRequest(1) && !d.NeedsRequest(0), "one arrow at a time strikes exactly one team");
        d.SetRequest(0, 5);
        Check(d.Request(0) == 0, "a team that is not struck never carries a request");
        d.SetRequest(1, 21);
        Check(d.Request(1) == 21 && !d.NeedsRequest(1), "the pending team request is remembered");
        Check(d.Accept(21, MotionCode.Hula, 0, Team.A, allowed) == -1 && d.Request(1) == 21, "the other team cannot answer the request");
        Check(d.Accept(21, MotionCode.Hula, 3, Team.B, allowed) == -1 && d.Request(1) == 21, "a single-seat result is not the team result");
        Check(d.Accept(21, MotionCode.Bow, 0, Team.B, allowed) == -1 && d.Request(1) == 21, "a motion outside the allowed defences does not count");
        Check(d.Accept(22, MotionCode.Hula, 0, Team.B, allowed) == -1 && d.Accept(0, MotionCode.Hula, 0, Team.B, allowed) == -1, "unknown or empty request ids never count");
        Check(d.Accept(21, MotionCode.Hula, 0, Team.B, null) == -1 && d.Request(1) == 21, "no allowed list means nothing is accepted");
        Check(d.Accept(21, MotionCode.Fusion, 0, Team.B, allowed) == 1 && d.Request(1) == 0 && d.IsStruck(1), "any allowed team motion answers the request once; the caller releases the team");
        Check(d.Accept(21, MotionCode.Fusion, 0, Team.B, allowed) == -1, "a duplicate result for a consumed request is ignored");
        Check(d.Release(1) && !d.IsStruck(1) && !d.Release(1), "release frees the team exactly once");
        d.Strike(0); d.SetRequest(0, 31);
        Check(d.Expire(31, out int team) && team == 0 && d.NeedsRequest(0) && !d.Expire(31, out _), "an expired request frees the slot for a new request exactly once");
        d.SetRequest(0, 32);
        Check(d.Accept(32, MotionCode.Tada, 0, Team.A, allowed) == 0 && d.Accept(32, MotionCode.Tada, 0, Team.A, allowed) == -1, "the new request is answered once");
        d.Strike(1); d.SetRequest(1, 40);
        d.ResetAll();
        Check(!d.AnyStruck && d.Request(0) == 0 && d.Request(1) == 0 && !d.Expire(40, out _), "reset clears every hit and request");
        Check(!d.Strike(-1) && !d.Strike(2) && !d.IsStruck(5) && !d.Release(3), "invalid teams are ignored");
    }
    private static void DevGestureRouting()
    {
        var manual = new ManualMotionSource(() => 0);
        manual.SetRound(RoundState.Start);
        for (int slot = 1; slot <= 4; slot++) manual.SetTracking(slot, TrackingState.Tracked);
        Check(manual.RequestedCode(1, MotionCode.Bow) == null && manual.RequestedCode(0, MotionCode.Bow) == null, "nothing requested: the dev gesture key has nothing to answer");
        manual.Request(new MotionRequest { requestId = 7, playerSlot = 1, team = Team.A, windowMs = 4000, motionCodes = new[] { MotionCode.CrocClap } });
        manual.Request(new MotionRequest { requestId = 8, playerSlot = 0, team = Team.B, windowMs = 4000, motionCodes = new[] { MotionCode.Bow, MotionCode.DodgeLeft } });
        Check(manual.RequestedCode(1, MotionCode.Bow) == MotionCode.CrocClap && manual.RequestedCode(2, MotionCode.Bow) == null, "a seat request is answered with its own code while the other seat stays silent");
        Check(manual.RequestedCode(3, MotionCode.Bow) == MotionCode.Bow && manual.RequestedCode(4, MotionCode.CrocClap) == MotionCode.Bow, "a team request prefers the simulated code when it accepts it, else its first code");
        int answered = 0;
        manual.GestureDetected += e => { if (e.requestId == 7 && e.motionCode == MotionCode.CrocClap && e.playerSlot == 1) answered++; };
        Check(manual.DetectGesture(1, manual.RequestedCode(1, MotionCode.Bow) ?? MotionCode.Bow) == 1 && answered == 1 && manual.RequestedCode(1, MotionCode.Bow) == null, "answering the request consumes it");
    }
    private static void ReleaseSeat()
    {
        using var core = new VisionInputCore(() => 0);
        var source = new Probe(); core.SetSource(source); core.SetRound(RoundState.Start);
        source.Row(1, RowState.Forward); source.Row(3, RowState.Backward);
        core.ReportApplied(0, AppliedInput.Forward, true);
        core.ReleasePlayerInput(0);
        Check(core.Players[0].HeldRow == RowState.None && core.DisplayedInput(core.Players[0]) == AppliedInput.None
            && core.Players[2].HeldRow == RowState.Backward, "passage release clears one seat without stopping another team");
    }
    private static void Router()
    {
        float now = 0;
        using var core = new VisionInputCore(() => now);
        var source = new Probe();
        var repeater = new HeldRowRepeater(.8f);
        int[] boats = new int[4];
        int strokes = 0; long captured = 0;
        core.StrokeReceived += (p, e) => { strokes++; captured = e.capturedAtMs; };
        core.RowStateChanged += (p, state) => { if (state != RowState.None) repeater.Arm(p.Player); };
        void Frame() { core.Tick(); repeater.Tick(core.Players, core.IsPlayerSignalLive, now, (p, d) => { boats[p.Player]++; return true; }, (p, a, h) => core.ReportApplied(p.Player, a, h), true); }
        core.SetSource(source);
        Check(core.Status.fps == 30 && core.Status.msPerFrame == 18, "status fields pass through the source");
        source.Stroke(1);
        Check(strokes == 0, "Ready ignores rowing");
        core.SetRound(RoundState.Start);
        Check(source.Round == RoundState.Start, "round forwarded to source");
        for (int i = 0; i < 4; i++)
        {
            var p = core.Players[i];
            Check(p.PlayerSlot == i + 1 && p.Team == i / 2 && p.Side == (i % 2 == 0 ? OarSide.Left : OarSide.Right), "slot mapping " + (i + 1));
            source.Stroke(i + 1, StrokeDirection.Backward);
        }
        Check(strokes == 4 && captured == 12345, "all slots and backward input preserve camera capture time");
        source.Stroke(0); source.Stroke(5); source.Stroke(1, (StrokeDirection)42);
        Check(strokes == 4, "invalid slots and directions ignored");
        source.Stroke(1, seq: 100); source.Stroke(1, seq: 1);
        Check(strokes == 6, "v0.1 sequence is diagnostic, not a transport gate");
        source.Row(1, RowState.Forward); source.Row(2, RowState.Forward); Frame();
        Check(boats[0] == 1 && core.DisplayedInput(core.Players[0]) == AppliedInput.Forward, "held row reaches the boat callback and display");
        now = 60; Frame();
        Check(boats[0] == 2 && core.Players[0].HeldRow == RowState.Forward, "change-only events do not expire an idle tracked source");
        source.Seats[0] = TrackingState.Lost; now = 61; Frame();
        Check(boats[0] == 2 && core.Players[0].HeldRow == RowState.None && core.DisplayedInput(core.Players[0]) == AppliedInput.None, "GetTracking polling releases a lost seat without an event");
        Check(boats[1] == 3, "another tracked seat continues rowing");
        source.Track(1, TrackingState.Tracked); now = 62; Frame();
        Check(boats[0] == 2, "tracking recovery does not resume an old held row");
        source.Row(1, RowState.Backward); now = 63; Frame();
        Check(boats[0] == 3 && core.DisplayedInput(core.Players[0]) == AppliedInput.Backward, "fresh backward row resumes");
        source.Track(1, TrackingState.OutOfArea); Frame();
        Check(core.Players[0].HeldRow == RowState.None, "OutOfArea releases input");
        core.SetSource(null);
        Check(core.Players[1].HeldRow == RowState.None && core.DisplayedInput(core.Players[1]) == AppliedInput.None, "source removal clears held input and display");
        int before = strokes; source.Stroke(2);
        Check(strokes == before && source.Round == RoundState.End, "old source is unsubscribed and stopped");
        var replacement = new Probe(); core.SetSource(replacement); replacement.Stroke(1);
        Check(strokes == before + 1 && core.Players[0].LastSequence == 1, "replacement accepts its first input");
        core.SetRound(RoundState.End); replacement.Stroke(1);
        Check(strokes == before + 1, "End stops one-shot and held input");
        core.SetRound(RoundState.Start); replacement.Row(1, RowState.Forward); Frame();
        now += 1;
        repeater.Tick(core.Players, core.IsPlayerSignalLive, now, (p, d) => false, (p, a, h) => core.ReportApplied(p.Player, a, h), true);
        Check(core.DisplayedInput(core.Players[0]) == AppliedInput.None, "a rejected boat stroke is not displayed as applied");
    }
    private static void Requests()
    {
        float now = 0;
        using var core = new VisionInputCore(() => now);
        var source = new Probe(); core.SetSource(source); core.SetRound(RoundState.Start);
        core.Request(Request(1));
        int allocated = core.AllocateRequestId();
        Check(allocated == 2 && core.AllocateRequestId() == 3, "request allocator skips active IDs and gives distinct IDs to motion consumers");
        core.Cancel(1);
        int gestures = 0, expired = 0, strokes = 0;
        core.GestureReceived += e => gestures++;
        core.RequestExpired += id => expired++;
        core.StrokeReceived += (p, e) => strokes++;
        source.Row(1, RowState.Forward);
        var request = Request(7);
        Check(core.Request(request) && source.LastRequest.requestId == 7, "request forwarded");
        Check(core.Players[0].HeldRow == RowState.None, "request immediately suppresses target's held row");
        source.Stroke(1); source.Stroke(2);
        Check(strokes == 1, "only requested player stops rowing");
        request.motionCodes[0] = MotionCode.Fusion; source.LastRequest.motionCodes[0] = MotionCode.Fusion;
        source.Gesture(7, MotionCode.Fusion); source.Gesture(7, MotionCode.Bow, 2);
        Check(gestures == 0, "wrong code/target and caller/provider mutation cannot change the pending contract");
        source.Gesture(7, MotionCode.Bow); source.Gesture(7, MotionCode.Bow);
        Check(gestures == 1 && core.PendingRequests == 0, "matching gesture accepted once");
        Check(source.Cancelled.Contains(7), "successful request ends provider detection");
        Check(core.Request(Request(8, 0, Team.B)), "team request forwarded");
        source.Gesture(8, MotionCode.Bow, 0, Team.A);
        Check(gestures == 1, "wrong team rejected");
        source.Gesture(8, MotionCode.DodgeLeft, 0, Team.B);
        Check(gestures == 2, "allowed alternative motion for the correct team accepted");
        core.Request(Request(9, ms: 1000)); now = 1.1f; core.Tick(); source.Gesture(9, MotionCode.Bow);
        Check(expired == 1 && gestures == 2 && source.Cancelled.Contains(9), "game deadline expires, cancels and ignores late gesture");
        core.Request(Request(10)); core.Cancel(10); source.Gesture(10, MotionCode.Bow);
        Check(gestures == 2, "cancelled request ignored");
        Check(!core.Request(Request(0)) && !core.Request(Request(12, 5)) && !core.Request(Request(12, ms: 0)), "malformed requests rejected");
        core.Request(Request(11)); core.SetRound(RoundState.Ready);
        Check(core.PendingRequests == 0 && source.Cancelled.Contains(11), "round change cancels all pending requests");
        core.SetRound(RoundState.Start); core.Request(Request(12)); core.SetSource(new Probe());
        Check(core.PendingRequests == 0 && source.Cancelled.Contains(12), "source replacement cancels old source requests");
    }
    private static void SimulatedGestures()
    {
        float now = 0;
        var fake = new ManualMotionSource(() => (long)(now * 1000));
        using var core = new VisionInputCore(() => now);
        core.SetSource(fake); core.SetRound(RoundState.Start);
        for (int slot = 1; slot <= 4; slot++) fake.SetTracking(slot, TrackingState.Tracked);
        var detected = new List<GestureEvent>();
        core.GestureReceived += detected.Add;
        for (int slot = 1; slot <= 4; slot++) core.Request(Request(100 + slot, slot, (Team)((slot - 1) / 2)));
        Check(fake.DetectGesture(1, MotionCode.Bow) == 1 && detected.Count == 1 && detected[0].playerSlot == 1
            && core.PendingRequests == 3, "1P bow leaves partner and other team pending");
        Check(fake.DetectGesture(1, MotionCode.Bow) == 0 && fake.DetectGesture(2, MotionCode.Eagle) == 0
            && core.PendingRequests == 3, "repeated and unrequested motions do not complete another request");
        Check(fake.DetectGesture(4, MotionCode.Bow) == 1 && detected[1].playerSlot == 4 && detected[1].team == Team.B
            && core.PendingRequests == 2, "4P motion targets only team 2 right seat");
        fake.DetectGesture(2, MotionCode.Bow); fake.DetectGesture(3, MotionCode.Bow);
        Check(core.PendingRequests == 0 && detected.Count == 4, "all four seats independently complete their motion");
        int id = 200;
        foreach (MotionCode motion in Enum.GetValues(typeof(MotionCode)))
        {
            core.Request(new MotionRequest { requestId = ++id, playerSlot = 2, team = Team.A, motionCodes = new[] { motion }, windowMs = 1000 });
            Check(fake.DetectGesture(2, motion) == 1 && detected[detected.Count - 1].motionCode == motion,
                "simulated motion uses the shared contract: " + motion);
        }
        core.Request(new MotionRequest { requestId = 300, playerSlot = 0, team = Team.B,
            motionCodes = new[] { MotionCode.Hula, MotionCode.Surprise }, windowMs = 3000 });
        Check(fake.DetectGesture(1, MotionCode.Hula) == 0 && fake.DetectGesture(3, MotionCode.Hula) == 0
            && fake.DetectGesture(3, MotionCode.Hula) == 0, "team request requires both of its participants");
        Check(fake.DetectGesture(4, MotionCode.Surprise) == 0 && fake.DetectGesture(4, MotionCode.Hula) == 1
            && detected[detected.Count - 1].playerSlot == 0 && detected[detected.Count - 1].team == Team.B,
            "different team motion codes cannot be combined into one success");
        core.Request(new MotionRequest { requestId = 301, playerSlot = 0, team = Team.A,
            motionCodes = new[] { MotionCode.Fusion }, windowMs = 3000 });
        fake.DetectGesture(1, MotionCode.Fusion);
        fake.SetTracking(2, TrackingState.Lost); fake.SetTracking(2, TrackingState.Tracked);
        Check(fake.DetectGesture(2, MotionCode.Fusion) == 0 && fake.DetectGesture(1, MotionCode.Fusion) == 1,
            "tracking loss clears partial team gesture progress");
        core.Request(Request(302)); fake.SetTracking(1, TrackingState.Lost);
        Check(fake.DetectGesture(1, MotionCode.Bow) == 0, "lost seat cannot fake a detected motion");
        fake.SetTracking(1, TrackingState.Tracked); now = 4; core.Tick();
        Check(fake.DetectGesture(1, MotionCode.Bow) == 0, "expired request cannot be completed by a key");
        core.Request(Request(303)); core.Cancel(303);
        Check(fake.DetectGesture(1, MotionCode.Bow) == 0 && fake.DetectGesture(0, MotionCode.Bow) == 0
            && fake.DetectGesture(5, MotionCode.Bow) == 0, "cancelled requests and invalid slots are ignored");
        core.Request(Request(304)); core.SetRound(RoundState.End);
        Check(fake.DetectGesture(1, MotionCode.Bow) == 0, "round end stops simulated gestures");
    }

    private static void Fake()
    {
        float now = 0;
        var fake = new ManualMotionSource(() => (long)(now * 1000));
        using var core = new VisionInputCore(() => now);
        core.SetSource(fake); core.SetRound(RoundState.Start);
        int strokes = 0, gestures = 0;
        core.StrokeReceived += (p, e) => strokes++;
        core.GestureReceived += e => gestures++;
        fake.Stroke(1);
        Check(strokes == 0, "fake source starts untracked");
        for (int slot = 1; slot <= 4; slot++) fake.SetTracking(slot, TrackingState.Tracked);
        Check(fake.Status.people == 4, "fake source reports tracked people without claiming inference fps");
        fake.Stroke(1); fake.Stroke(2, StrokeDirection.Backward);
        Check(strokes == 2, "fake and real sources share the same typed stroke path");
        fake.Row(1, RowState.Forward); core.Request(Request(1)); fake.Stroke(1); fake.Stroke(2);
        Check(strokes == 3 && fake.GetRow(1) == RowState.None, "fake source suppresses rowing while a gesture is requested");
        fake.DetectFirstRequestedGesture(); fake.DetectFirstRequestedGesture();
        Check(gestures == 1, "manual gesture helper resolves exactly one pending request");
        fake.Row(2, RowState.Forward); fake.SetTracking(2, TrackingState.Lost);
        Check(core.Players[1].HeldRow == RowState.None, "fake tracking loss emits input release");
        fake.SetTracking(2, TrackingState.Tracked);
        Check(core.Players[1].HeldRow == RowState.None, "fake recovery waits for new input");
        fake.Row(1, RowState.Forward); core.SetRound(RoundState.End);
        Check(fake.GetRow(1) == RowState.None && core.Players[0].HeldRow == RowState.None, "End clears both source and receiver");
    }

    private static void Outcome()
    {
        float[] none = { -1f, -1f };
        Check(RaceOutcome.Winner(none) == RaceOutcome.NoWinner && !RaceOutcome.IsOver(none, 500f, 15f, 0f), "no finisher: no winner and no end without a time limit");
        Check(RaceOutcome.IsOver(none, 300f, 15f, 300f) && !RaceOutcome.IsOver(none, 299f, 15f, 300f), "time limit ends a race nobody finished");
        float[] first = { 90f, -1f };
        Check(RaceOutcome.Winner(first) == 0 && !RaceOutcome.IsOver(first, 100f, 15f, 0f) && RaceOutcome.IsOver(first, 105f, 15f, 0f), "first across the line wins; the second team gets the grace period");
        Check(Math.Abs(RaceOutcome.GraceRemaining(first, 100f, 15f) - 5f) < 1e-4f && RaceOutcome.GraceRemaining(first, 120f, 15f) == 0f, "grace countdown for the slower team");
        float[] second = { -1f, 80f };
        Check(RaceOutcome.Winner(second) == 1 && RaceOutcome.IsOver(second, 95f, 15f, 0f), "team 2 finishing first wins the same way");
        float[] both = { 95f, 92f };
        Check(RaceOutcome.Winner(both) == 1 && RaceOutcome.IsOver(both, 95f, 15f, 0f) && RaceOutcome.GraceRemaining(both, 95f, 15f) == 0f, "both finished: faster time wins, race over at once");
        float[] tie = { 90f, 90f };
        Check(RaceOutcome.Winner(tie) == 0, "exact tie resolves to team 1 deterministically");
        Check(RaceOutcome.Winner(null) == RaceOutcome.NoWinner && !RaceOutcome.IsOver(null, 10f, 15f, 0f) && RaceOutcome.Winner(new[] { 1f }) == RaceOutcome.NoWinner, "malformed finish arrays never produce a winner");
    }
}
