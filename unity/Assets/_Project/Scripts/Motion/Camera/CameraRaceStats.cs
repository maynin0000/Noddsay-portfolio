// 경기 하나의 카메라 인식 요약 — 서버 카메라 진단 로그 schema 1(docs/api/camera-logs.md)의 요약 JSON을 만든다.
// 경기 출발(Begin) ~ 끝 · 그만둠(End) 사이만 센다(준비 · 튜토리얼 · 결과 화면 제외, 이 게임에는 일시정지가 없음).
// 카메라 모듈(CameraMotionSource)이 장면 · 요청 · 노 젓기 · 자리 상태를 알려 주고, 서버는 숫자를 다시 계산하지 않는다.
// 정의(2026-11-06 백엔드와 합의):
//   요청 결과: 성공(창 시간 안에 인식) · 시간 초과(창 시간이 지나 게임이 거둠, 창 뒤 인식 포함) · 취소(창 전에 게임이 거둠 — 장애물 통과 · 요청 교체 · 경기 끝).
//              창이 끝나기 0.25초 안에 거둔 것도 시간 초과(번개 방어는 방어 시간이 끝나는 장면에서 거둬서 창보다 수십 ms 일찍 거둔다 — 11-10 운영 기록, S15P31A206-263).
//              성공률 = 성공 ÷ (성공 + 시간 초과). 팀 요청은 한 건(자리 둘로 나눠 세지 않음).
//   trackingLostTimeouts: 시간 초과 중 창 시간의 절반 넘게 대상을 못 본 것(팀 요청은 두 자리가 다 잡혀 있어야 '봄' — 팀 동작은 둘 다 해야 해서)
//   반응 시간: 요청을 받은 때 → 처음 인식, 성공만. 중앙값 · 90% 값(선형 보간, numpy 기본과 같음), 정수 ms
//   사람 인식 비율: 자리가 Tracked(플레이어로 잡힘)인 장면 수 ÷ 카메라 장면 수.
//              카메라가 0.5초 넘게 장면을 안 주면 그 틈 전체를 cameraDownMs로(경기 시작 ~ 첫 장면, 마지막 장면 ~ 끝 포함)
//   노 젓기: 상태(앞 · 뒤 · 안 함)별 시간 — 그 자리가 잡혀 있던 장면 사이만(틈 0.5초 이하), 못 본 동안은 어느 상태로도 안 셈.
//              진입 횟수 — 경기 중에 그 상태로 바뀐 횟수(출발 때 상태는 안 셈). 보트에 실제로 들어간 젓기 수가 아니다.
//   튐: 앞으로가 끝나고 1초 안에 시작한 뒤로가 1초도 안 돼 끝남(경기 끝에 닫힌 것도). 긴 뒤로: 1초 이상 이어진 뒤로
//   웃음: 팀 두 사람 웃음 점수 합 ≥ 0.6(하이라이트와 같은 기준)인 장면이 1초 안으로 이어지면 한 덩어리.
//              smileSeconds = 덩어리마다 처음 ~ 마지막 장면 시간의 합, peakSmileScore = 합의 최댓값(0~2)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Noddsay.Motion
{
    public sealed class CameraRaceStats
    {
        public const int Schema = 1;
        public const double DownGapMs = 500, FlipMs = 1000, SmileJoinMs = 1000;
        public const float SmileOn = 0.6f;
        const int MaxGroups = 128, MaxSummaryBytes = 16 * 1024, MaxNear = 64, MaxLatency = 400;
        public const double CancelAsTimeoutMs = 250; // 창이 끝나기 이만큼 안에 거두면 시간 초과(VisionInputCore와 같음)

        sealed class Seat
        {
            public int Present, Lost, Flips, Sustained;
            public readonly double[] RowMs = new double[3];
            public readonly int[] Entries = new int[3];
            public bool Tracked;           // 지금(이벤트로 바뀜)
            public bool FrameTracked;      // 지난 장면 때(시간 세기)
            public RowState Row = RowState.None;
            public double BackStart = -1, BackGap = double.PositiveInfinity, FwdEnd = double.NegativeInfinity;
        }

        sealed class Req
        {
            public int Slot;
            public Team Team;
            public double At, Window, SeenMs, CancelAt = -1;
            public string Key;
            public List<(int slot, CameraMotionCore.SeatNear near)> Near; // 요청이 끝날 때 판정기가 알린 근접 점수(시간 초과면 요약 "near"에)
        }

        sealed class Group
        {
            public string Motion, Target;
            public int TargetId, Asked, Ok, TimedOut, Cancelled, LostTimeouts;
            public readonly List<double> Ms = new();
        }

        sealed class SmileTeam
        {
            public int Moments;
            public double Ms, LastOn = double.NegativeInfinity;
            public float Peak;
        }

        readonly Func<double> m_Now;
        readonly Seat[] m_Seats = new Seat[4];
        readonly Dictionary<int, Req> m_Open = new();
        readonly Dictionary<string, Group> m_Groups = new();
        readonly List<Group> m_Order = new();
        readonly SmileTeam[] m_Smile = new SmileTeam[2];
        readonly List<int> m_Done = new();
        readonly List<string> m_Near = new(); // 시간 초과한 요청의 대상 자리별 근접 점수(JSON 객체, 최대 MaxNear)
        double m_Start, m_LastFrame, m_DownMs, m_InferMs;
        int m_Frames, m_GameFrames;

        public bool Active { get; private set; }
        public Guid EventId { get; private set; }
        // 튜토리얼 로그(S15P31A206-284): 이어진 경기의 eventId를 #meta · 요약의 "raceEventId" 칸에 남긴다(경기를 안 했으면 null).
        // LinksRace가 false(경기 로그)면 칸 자체를 쓰지 않는다.
        public bool LinksRace { get; set; }
        public Guid? RaceEventId { get; set; }
        public DateTimeOffset StartedAt { get; private set; }
        public double ElapsedMs => Active ? Now - m_Start : 0;

        // nowMs: 시험용 시계(없으면 Stopwatch — 에디터에서 플레이를 끌 때 Time 값이 되돌아가도 영향 없음)
        public CameraRaceStats(Func<double> nowMs = null)
        {
            if (nowMs == null)
            {
                var sw = Stopwatch.StartNew();
                nowMs = () => sw.Elapsed.TotalMilliseconds;
            }
            m_Now = nowMs;
        }

        double Now => m_Now();

        // 경기 출발. tracking · row: 지금 자리 상태(처음부터 빈 자리는 놓침으로 세지 않음)
        public void Begin(Guid eventId, DateTimeOffset startedAt, Func<int, TrackingState> tracking, Func<int, RowState> row)
        {
            EventId = eventId;
            StartedAt = startedAt;
            m_Start = m_LastFrame = Now;
            m_DownMs = m_InferMs = 0;
            m_Frames = m_GameFrames = 0;
            m_Open.Clear();
            m_Groups.Clear();
            m_Order.Clear();
            m_Near.Clear();
            for (var i = 0; i < 4; i++)
            {
                var s = m_Seats[i] = new Seat();
                s.Tracked = s.FrameTracked = tracking(i + 1) == TrackingState.Tracked;
                s.Row = row(i + 1);
                if (s.Row == RowState.Backward) s.BackStart = m_Start; // 출발 때 이미 뒤로(진입은 안 셈)
            }
            m_Smile[0] = new SmileTeam();
            m_Smile[1] = new SmileTeam();
            Active = true;
        }

        public void Cancel() => Active = false; // 기록하지 않고 버림

        // 게임 장면마다(평균 게임 fps)
        public void GameFrame() { if (Active) m_GameFrames++; }

        // 카메라 장면마다. tracking: 자리 상태, smile[자리 - 1]: 웃음 점수(0~1, 못 봤으면 음수, 웃음 모델이 없으면 null), inferMs: 이 장면 인식 시간
        public void Frame(Func<int, TrackingState> tracking, IReadOnlyList<float> smile, double inferMs)
        {
            if (!Active) return;
            var now = Now;
            FinishCancels(now);
            var dt = now - m_LastFrame;
            var gap = dt > DownGapMs;
            if (gap) m_DownMs += dt;
            m_LastFrame = now;
            m_Frames++;
            m_InferMs += inferMs;

            for (var i = 0; i < 4; i++)
            {
                var s = m_Seats[i];
                var tracked = tracking(i + 1) == TrackingState.Tracked;
                if (tracked) s.Present++;
                if (s.FrameTracked && tracked && !gap) s.RowMs[(int)s.Row] += dt;
                s.FrameTracked = tracked;
            }

            if (!gap)
                foreach (var r in m_Open.Values)
                    if (r.CancelAt < 0 && Seen(r, tracking)) r.SeenMs += dt;

            if (smile != null)
                for (var team = 0; team < 2; team++)
                {
                    float sum = 0;
                    for (var k = 0; k < 2; k++)
                    {
                        var v = smile[team * 2 + k];
                        if (v > 0) sum += v;
                    }
                    if (sum < SmileOn) continue;
                    var st = m_Smile[team];
                    if (now - st.LastOn <= SmileJoinMs) st.Ms += now - st.LastOn;
                    else st.Moments++;
                    st.LastOn = now;
                    if (sum > st.Peak) st.Peak = sum;
                }
        }

        static bool Seen(Req r, Func<int, TrackingState> tracking)
        {
            if (r.Slot > 0) return tracking(r.Slot) == TrackingState.Tracked;
            var first = (int)r.Team * 2 + 1;
            return tracking(first) == TrackingState.Tracked && tracking(first + 1) == TrackingState.Tracked;
        }

        public void Tracking(int slot, TrackingState state)
        {
            if (!Active || slot < 1 || slot > 4) return;
            var s = m_Seats[slot - 1];
            var tracked = state == TrackingState.Tracked;
            if (s.Tracked && !tracked) s.Lost++;
            s.Tracked = tracked;
        }

        public void Row(int slot, RowState state)
        {
            if (!Active || slot < 1 || slot > 4) return;
            var s = m_Seats[slot - 1];
            if (s.Row == state) return;
            var now = Now;
            if (s.Row == RowState.Backward) CloseBackward(s, now);
            if (s.Row == RowState.Forward) s.FwdEnd = now;
            s.Row = state;
            s.Entries[(int)state]++;
            if (state == RowState.Backward)
            {
                s.BackStart = now;
                s.BackGap = now - s.FwdEnd;
            }
        }

        static void CloseBackward(Seat s, double now)
        {
            if (s.BackStart < 0) return;
            var ms = now - s.BackStart;
            if (ms >= FlipMs) s.Sustained++;
            else if (s.BackGap <= FlipMs) s.Flips++;
            s.BackStart = -1;
        }

        public void Request(MotionRequest r)
        {
            if (!Active || r == null || r.motionCodes == null || r.motionCodes.Length == 0 || r.windowMs <= 0) return;
            var motion = string.Join("|", r.motionCodes);
            var target = r.playerSlot > 0 ? "slot" : "team";
            var targetId = r.playerSlot > 0 ? r.playerSlot : (int)r.team + 1;
            var key = motion + ":" + target + ":" + targetId;
            if (!m_Groups.ContainsKey(key))
            {
                if (m_Groups.Count >= MaxGroups) return;
                var g = new Group { Motion = motion, Target = target, TargetId = targetId };
                m_Groups[key] = g;
                m_Order.Add(g);
            }
            if (m_Open.TryGetValue(r.requestId, out var old)) Resolve(old, Now); // 같은 번호로 다시 요청: 앞 요청은 거둔 것
            m_Groups[key].Asked++;
            m_Open[r.requestId] = new Req { Slot = r.playerSlot, Team = r.team, At = Now, Window = r.windowMs, Key = key };
        }

        // 카메라가 인식해 보냄. 게임(VisionInputCore)은 창 시간이 지났으면 받지 않는다 → 시간 초과
        public void Gesture(int requestId)
        {
            if (!Active || !m_Open.TryGetValue(requestId, out var r)) return;
            var now = Now;
            var ms = now - r.At;
            m_Open.Remove(requestId);
            var g = m_Groups[r.Key];
            if (ms <= r.Window)
            {
                g.Ok++;
                g.Ms.Add(ms);
            }
            else TimedOut(g, r);
        }

        // 판정기가 요청을 끝내며 알린 근접 점수(CameraMotionCore.RequestNear). 그 요청이 시간 초과로 끝나면 요약 "near"에 남긴다.
        public void Near(int requestId, int slot, CameraMotionCore.SeatNear near)
        {
            if (!Active || !m_Open.TryGetValue(requestId, out var r)) return;
            (r.Near ??= new List<(int, CameraMotionCore.SeatNear)>()).Add((slot, near));
        }

        // 게임이 요청을 거둠. 성공해도 게임이 바로 거두므로(같은 장면에서 인식 알림과 순서가 바뀔 수 있음) 다음 장면에서 정한다.
        public void CancelRequest(int requestId)
        {
            if (!Active || !m_Open.TryGetValue(requestId, out var r) || r.CancelAt >= 0) return;
            r.CancelAt = Now;
        }

        void FinishCancels(double now)
        {
            m_Done.Clear();
            foreach (var kv in m_Open)
                if (kv.Value.CancelAt >= 0) m_Done.Add(kv.Key);
            foreach (var id in m_Done)
            {
                var r = m_Open[id];
                m_Open.Remove(id);
                Resolve(r, r.CancelAt);
            }
        }

        // 인식 없이 끝난 요청: 창 시간이 다 지났으면 시간 초과, 아니면 취소
        void Resolve(Req r, double at)
        {
            var g = m_Groups[r.Key];
            if (at - r.At >= r.Window - CancelAsTimeoutMs) TimedOut(g, r);
            else g.Cancelled++;
        }

        void TimedOut(Group g, Req r)
        {
            g.TimedOut++;
            if (r.SeenMs < r.Window / 2) g.LostTimeouts++;
            if (r.Near == null) return;
            foreach (var (slot, n) in r.Near)
            {
                if (m_Near.Count >= MaxNear) break;
                var j = new Json();
                j.Open().Str("motion", g.Motion).Str("target", g.Target).Num("targetId", g.TargetId).Num("slot", slot)
                    .Num("share", Math.Round(n.Share, 2));
                if (n.Best.Known)
                    j.Num("slack", Math.Round(n.Best.Slack, 3)).Str("cond", n.Best.Cond).Num("value", Math.Round(n.Best.Value, 3))
                        .Bool("above", n.Best.Above).Num("threshold", n.Best.Threshold);
                else j.Null("slack").Null("cond").Null("value").Null("above").Null("threshold");
                m_Near.Add(j.Close().ToString());
            }
        }

        // 경기 끝(completed) · 그만둠. camera: 웹캠 이름 · 크기, clipSeconds[팀]: 하이라이트 길이(없으면 null), meta: 버전 · 맵.
        // shadow: 그림자 판정 결과 JSON 배열(S15P31A206-259, 서버가 그대로 보관하는 확장 칸 "shadow").
        // 확장 칸(S15P31A206-263): "latency" = 성공한 요청의 요청→인식 ms(묶음마다, 경기를 넘어 중앙값을 모으려고), "near" = 시간 초과한 요청의 근접 점수.
        // 16KB를 넘기면 near → shadow → latency 순서로 뺀다(기본 요약은 그대로).
        // 요약 JSON(schema 1, 한 줄)을 돌려주고 기록을 멈춘다.
        public string End(bool completed, CameraInfo camera, double[] clipSeconds, RaceMeta meta, string shadow = null)
        {
            if (!Active) return null;
            var now = Now;
            FinishCancels(now);
            foreach (var r in m_Open.Values) Resolve(r, now); // 아직 걸려 있던 요청: 경기 끝으로 회수(창이 다 지났으면 시간 초과)
            m_Open.Clear();
            foreach (var s in m_Seats)
                if (s.Row == RowState.Backward) CloseBackward(s, now);
            Active = false;

            var duration = Math.Max(0, now - m_Start);
            if (now - m_LastFrame > DownGapMs) m_DownMs += now - m_LastFrame;
            var down = Math.Min(duration, m_DownMs);
            var activeSec = (duration - down) / 1000;
            var sec = duration / 1000;

            var j = new Json();
            j.Open();
            j.Num("schema", Schema).Str("eventId", EventId.ToString("D"));
            RaceLink(j);
            j.Str("clientVersion", meta.ClientVersion)
                .Str("mapId", meta.MapId).Str("mapVersion", meta.MapVersion).Str("rulesVersion", meta.RulesVersion)
                .Str("startedAt", StartedAt.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
                .Num("durationMs", (long)Math.Round(duration)).Str("endReason", completed ? "completed" : "aborted");
            j.Obj("camera").Str("name", camera.Name).Num("width", Math.Max(1, camera.Width)).Num("height", Math.Max(1, camera.Height))
                .Num("fps", activeSec >= 1 ? Math.Min(1000, Math.Round(m_Frames / activeSec, 1)) : 0)
                .Num("frameCount", m_Frames).Num("cameraDownMs", (long)Math.Round(down)).Close();
            j.Obj("perf").Num("inferMsAvg", m_Frames > 0 ? Math.Round(m_InferMs / m_Frames, 1) : 0)
                .Num("gameFpsAvg", sec >= 1 ? Math.Min(10000, Math.Round(m_GameFrames / sec, 1)) : 0).Close();

            j.Arr("seats");
            for (var i = 0; i < 4; i++)
            {
                var s = m_Seats[i];
                j.Open().Num("slot", i + 1).Num("presentFrames", s.Present);
                if (m_Frames > 0) j.Num("presentRatio", Math.Round(s.Present / (double)m_Frames, 4));
                else j.Null("presentRatio");
                j.Num("lostCount", s.Lost);
                j.Obj("rowSeconds").Num("forward", RowSec(s, RowState.Forward)).Num("backward", RowSec(s, RowState.Backward)).Num("none", RowSec(s, RowState.None)).Close();
                j.Obj("rowEntries").Num("forward", s.Entries[(int)RowState.Forward]).Num("backward", s.Entries[(int)RowState.Backward]).Num("none", s.Entries[(int)RowState.None]).Close();
                j.Num("forwardToBackwardFlips", s.Flips).Num("sustainedBackwardCount", s.Sustained).Close();
            }
            j.CloseArr();

            var reqStart = j.Length;
            j.Arr("requests");
            var groups = new List<Group>(m_Order);
            groups.Sort((a, b) => b.Asked.CompareTo(a.Asked)); // 16KB를 넘으면 적게 요청된 것부터 뺀다
            var kept = 0;
            foreach (var g in groups)
            {
                j.Open().Str("motion", g.Motion).Str("target", g.Target).Num("targetId", g.TargetId)
                    .Num("asked", g.Asked).Num("recognized", g.Ok).Num("timedOut", g.TimedOut).Num("cancelled", g.Cancelled)
                    .Num("trackingLostTimeouts", g.LostTimeouts);
                if (g.Ms.Count == 0) j.Null("medianMs").Null("p90Ms");
                else
                {
                    g.Ms.Sort();
                    j.Num("medianMs", Math.Min((long)Math.Round(duration), (long)Math.Round(Quantile(g.Ms, 0.5))))
                        .Num("p90Ms", Math.Min((long)Math.Round(duration), (long)Math.Round(Quantile(g.Ms, 0.9))));
                }
                j.Close();
                if (++kept >= MaxGroups) break;
            }
            j.CloseArr();

            j.Obj("highlight").Arr("teams");
            for (var team = 0; team < 2; team++)
            {
                var st = m_Smile[team];
                var clip = clipSeconds != null && team < clipSeconds.Length ? clipSeconds[team] : 0;
                j.Open().Num("team", team + 1).Num("clipSeconds", Clamp(Math.Round(clip, 1), sec))
                    .Num("smileMoments", st.Moments).Num("smileSeconds", Clamp(Math.Round(st.Ms / 1000, 2), sec))
                    .Num("peakSmileScore", Math.Min(2, Math.Round(st.Peak, 2))).Close();
            }
            j.CloseArr().Close();
            j.Close();

            var json = j.ToString();
            if (Encoding.UTF8.GetByteCount(json) > MaxSummaryBytes)
            {
                // 요청 묶음이 너무 많음(거의 없음): 요청 목록을 비운다(나머지 값은 그대로)
                var end = json.IndexOf("],\"highlight\"", reqStart, StringComparison.Ordinal);
                if (end > 0) json = json.Substring(0, reqStart) + "\"requests\":[" + json.Substring(end);
            }
            // 확장 칸: 넣었을 때 16KB 안이면 넣는다(latency → shadow → near 순서로 우선)
            var latency = LatencyJson(groups);
            var near = m_Near.Count > 0 ? "[" + string.Join(",", m_Near) + "]" : null;
            foreach (var (key, value) in new[] { ("latency", latency), ("shadow", shadow), ("near", near) })
            {
                if (string.IsNullOrEmpty(value) || !json.EndsWith("}", StringComparison.Ordinal)) continue;
                var with = json.Substring(0, json.Length - 1) + ",\"" + key + "\":" + value + "}";
                if (Encoding.UTF8.GetByteCount(with) <= MaxSummaryBytes) json = with;
            }
            return json;
        }

        // "latency": 묶음마다 성공한 요청의 요청→인식 ms(정수, 경기 전체 최대 MaxLatency개). 성공이 없으면 null
        static string LatencyJson(List<Group> groups)
        {
            var sb = new StringBuilder("[");
            var total = 0;
            foreach (var g in groups)
            {
                if (g.Ms.Count == 0 || total >= MaxLatency) continue;
                if (sb.Length > 1) sb.Append(',');
                var j = new Json();
                j.Open().Str("motion", g.Motion).Str("target", g.Target).Num("targetId", g.TargetId);
                sb.Append(j.ToString()).Append(",\"ms\":[");
                for (var i = 0; i < g.Ms.Count && total < MaxLatency; i++, total++)
                    sb.Append(i > 0 ? "," : "").Append(((long)Math.Round(g.Ms[i])).ToString(CultureInfo.InvariantCulture));
                sb.Append("]}");
            }
            return sb.Length > 1 ? sb.Append(']').ToString() : null;
        }

        // 경기 원본 첫 줄(#meta 뒤) JSON: 서버는 schema · eventId만 확인한다
        public string MetaJson(CameraInfo camera, RaceMeta meta)
        {
            var j = new Json();
            j.Open().Num("schema", Schema).Str("eventId", EventId.ToString("D"));
            RaceLink(j);
            j.Str("clientVersion", meta.ClientVersion)
                .Str("mapId", meta.MapId).Str("startedAt", StartedAt.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
                .Str("camera", camera.Name).Num("width", camera.Width).Num("height", camera.Height).Close();
            return j.ToString();
        }

        void RaceLink(Json j)
        {
            if (!LinksRace) return;
            if (RaceEventId.HasValue) j.Str("raceEventId", RaceEventId.Value.ToString("D"));
            else j.Null("raceEventId");
        }

        double RowSec(Seat s, RowState state) => Math.Round(s.RowMs[(int)state] / 1000, 2);
        static double Clamp(double v, double sec) => Math.Max(0, Math.Min(v, Math.Floor(sec * 100) / 100));

        // 선형 보간 분위수(numpy 기본). sorted는 오름차순.
        public static double Quantile(List<double> sorted, double q)
        {
            if (sorted.Count == 1) return sorted[0];
            var pos = q * (sorted.Count - 1);
            var lo = (int)Math.Floor(pos);
            var hi = Math.Min(lo + 1, sorted.Count - 1);
            return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
        }

        // ---- 작은 JSON 쓰개(한 줄, 숫자는 문화권 무관) ----
        sealed class Json
        {
            readonly StringBuilder m_Sb = new();
            bool m_Comma;
            public int Length => m_Sb.Length;

            Json Key(string k)
            {
                if (m_Comma) m_Sb.Append(',');
                if (k != null) { Quote(k); m_Sb.Append(':'); }
                m_Comma = true;
                return this;
            }

            public Json Open(string k = null) { Key(k); m_Sb.Append('{'); m_Comma = false; return this; }
            public Json Obj(string k) => Open(k);
            public Json Close() { m_Sb.Append('}'); m_Comma = true; return this; }
            public Json Arr(string k) { Key(k); m_Sb.Append('['); m_Comma = false; return this; }
            public Json CloseArr() { m_Sb.Append(']'); m_Comma = true; return this; }
            public Json Null(string k) { Key(k); m_Sb.Append("null"); return this; }
            public Json Num(string k, long v) { Key(k); m_Sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }

            public Json Num(string k, double v)
            {
                Key(k);
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                m_Sb.Append(v.ToString("0.####", CultureInfo.InvariantCulture));
                return this;
            }

            public Json Str(string k, string v) { Key(k); Quote(v); return this; }
            public Json Bool(string k, bool v) { Key(k); m_Sb.Append(v ? "true" : "false"); return this; }

            void Quote(string v)
            {
                m_Sb.Append('"');
                foreach (var c in v ?? "")
                {
                    if (c == '"' || c == '\\') m_Sb.Append('\\').Append(c);
                    else if (c < 0x20) m_Sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else m_Sb.Append(c);
                }
                m_Sb.Append('"');
            }

            public override string ToString() => m_Sb.ToString();
        }
    }

    // 요약에 같이 보내는 웹캠 정보
    public struct CameraInfo
    {
        public string Name;
        public int Width, Height;
    }

    // 요약에 같이 보내는 버전 · 맵(서버는 빈 글자 · 128자 넘음 · 제어 문자를 받지 않음 → Clean)
    public struct RaceMeta
    {
        public string ClientVersion, MapId, MapVersion, RulesVersion;

        public static string Clean(string v, string fallback)
        {
            if (string.IsNullOrWhiteSpace(v)) return fallback;
            var sb = new StringBuilder();
            foreach (var c in v.Trim())
                if (!char.IsControl(c) && sb.Length < 128) sb.Append(c);
            return sb.Length > 0 ? sb.ToString() : fallback;
        }
    }
}
