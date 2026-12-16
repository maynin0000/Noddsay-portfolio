using System;
using System.Collections.Generic;
using Noddsay.Motion;

namespace Noddsay.Editor
{
    /// <summary>Pure input-contract checks; callable in Edit Mode without cameras, scenes or Play Mode.</summary>
    public static class MotionRequestLifecycleReview
    {
        public static string Run()
        {
            var results = new List<string>();
            float now = 0;
            var source = new ManualMotionSource(() => (long)(now * 1000));
            for (int p = 1; p <= 4; p++) source.SetTracking(p, TrackingState.Tracked);
            using var core = new VisionInputCore(() => now);
            core.SetSource(source);
            core.SetRound(RoundState.Start);
            int changes = 0, expired = 0, completed = 0;
            var snapshot = new List<MotionRequest>();
            core.RequestsChanged += () => { changes++; core.CopyPendingRequestsTo(snapshot); };
            core.RequestExpired += _ => expired++;
            core.GestureReceived += _ => completed++;

            var original = Request(1, 1, MotionCode.Bow);
            Check(core.Request(original) && changes == 1 && snapshot.Count == 1,
                "an accepted request notifies the guide with its player, team and motion", results);
            Check(snapshot[0].playerSlot == 1 && snapshot[0].team == Team.A && snapshot[0].motionCodes[0] == MotionCode.Bow,
                "snapshot preserves the authoritative request target", results);
            original.motionCodes[0] = MotionCode.Peek;
            snapshot[0].motionCodes[0] = MotionCode.Fusion;
            snapshot[0].playerSlot = 4;
            snapshot[0].requestId = 99;
            core.CopyPendingRequestsTo(snapshot);
            Check(snapshot.Count == 1 && snapshot[0].motionCodes[0] == MotionCode.Bow
                && snapshot[0].playerSlot == 1 && snapshot[0].requestId == 1,
                "editing caller or guide copies cannot change the pending input contract", results);

            core.Request(Request(2, 3, MotionCode.Peek));
            source.DetectGesture(1, MotionCode.Bow);
            Check(completed == 1 && snapshot.Count == 1 && snapshot[0].requestId == 2
                && snapshot[0].team == Team.B,
                "completing team A removes only its guide and preserves team B", results);
            int before = changes;
            core.Cancel(777);
            Check(changes == before, "unknown cancellations do not issue false invalidations", results);
            core.Cancel(2);
            Check(snapshot.Count == 0 && changes == before + 1,
                "explicit cancellation clears the guide snapshot", results);

            core.Request(Request(3, 2, MotionCode.CrocClap));
            now = 4;
            core.Tick();
            Check(expired == 1 && snapshot.Count == 0,
                "an expired gesture window clears its guide", results);
            core.Request(Request(4, 1, MotionCode.Bow));
            core.Request(Request(5, 4, MotionCode.Bow));
            core.SetRound(RoundState.End);
            Check(snapshot.Count == 0 && core.PendingRequests == 0,
                "round end clears both teams' pending guides", results);
            before = changes;
            Check(!core.Request(Request(6, 1, MotionCode.Bow)) && changes == before,
                "a rejected request never creates a guide", results);
            core.SetRound(RoundState.Start);
            core.Request(Request(7, 1, MotionCode.Bow));
            var replacement = new ManualMotionSource(() => (long)(now * 1000));
            core.SetSource(replacement);
            Check(snapshot.Count == 0 && !core.IsRequestPending(7),
                "changing the input source cancels old-source guides", results);

            var immediate = new ImmediateSource();
            core.SetSource(immediate);
            core.Request(Request(8, 1, MotionCode.CircleO));
            Check(snapshot.Count == 0 && completed == 2 && !core.IsRequestPending(8),
                "a source that completes inside Request cannot leave a phantom guide", results);
            immediate.Immediate = true;
            core.GestureReceived += e =>
            {
                if (e.requestId != 9) return;
                immediate.Immediate = false;
                core.Request(Request(10, 2, MotionCode.CrocClap));
            };
            core.Request(Request(9, 1, MotionCode.CrocClap));
            Check(snapshot.Count == 1 && snapshot[0].requestId == 10 && !core.IsRequestPending(9),
                "a synchronous completion followed by a reentrant next request exposes only the latest request", results);
            core.Dispose();
            Check(snapshot.Count == 0, "disconnect/dispose clears the final guide", results);
            return string.Join("\n", results) + "\nPASS " + results.Count + " motion request lifecycle checks";
        }

        private static MotionRequest Request(int id, int slot, MotionCode code) => new MotionRequest
        {
            requestId = id, playerSlot = slot, team = (Team)((slot - 1) / 2),
            motionCodes = new[] { code }, windowMs = 3000
        };
        private static void Check(bool condition, string message, List<string> results)
        {
            if (!condition) throw new InvalidOperationException(message);
            results.Add("PASS " + message);
        }

        private sealed class ImmediateSource : IMotionSource
        {
            public bool Immediate = true;
            public event Action<StrokeEvent> StrokeDetected { add { } remove { } }
            public event Action<RowStateEvent> RowStateChanged { add { } remove { } }
            public event Action<TrackingEvent> TrackingChanged { add { } remove { } }
            public event Action<GestureEvent> GestureDetected;
            public TrackingState GetTracking(int slot) => TrackingState.Tracked;
            public MotionStatus Status => new MotionStatus(0, 4, 0);
            public void Request(MotionRequest request)
            {
                if (Immediate) GestureDetected?.Invoke(new GestureEvent
                {
                    requestId = request.requestId, playerSlot = request.playerSlot, team = request.team,
                    motionCode = request.motionCodes[0], confidence01 = 1
                });
            }
            public void Cancel(int id) { }
            public void SetRound(RoundState state) { }
        }
    }
}
