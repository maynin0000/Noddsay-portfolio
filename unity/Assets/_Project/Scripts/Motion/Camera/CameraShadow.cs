// 그림자 판정(UnityEngine 없이, S15P31A206-259). 경기 동안 실제 판정기 옆에서 다른 기준값(MoveThresholds)의 판정기를 같이 돌린다.
// 같은 장면 · 같은 게임 요청을 받지만 결과는 게임에 보내지 않고 로그(SHADOW 줄)와 경기 요약("shadow")에만 남긴다 — 플레이어는 차이를 모른다.
//   · 요청 결과는 경기 요약과 같은 정의: 창 시간 안에 잡으면 성공, 창이 지나면 시간 초과, 게임이 창 전에 거두면 취소.
//     단 게임이 실제 판정기의 인식 때문에 거둔 요청은 그림자에게는 거두지 않는다(그림자가 스스로 잡거나 창이 끝날 때까지 본다).
//   · 요청이 걸리지 않은 자리에서 동작이 켜져 있던 시간(오인식 의심 — 켜져 있으면 그 자리 노 젓기도 안 봄), 노 젓기 전진 시간, 팀 X · 팀 독수리 횟수.
// 비교 기준으로 '지금 기준'(기본값) 그림자도 같이 돌린다(후보가 있을 때만). 그 결과는 실제 판정과 같아야 한다.
// 후보는 Resources/camera-shadow.txt(한 줄에 하나: 이름: 기준=값; …, 최대 2개)에서 읽는다(CameraMotionSource).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Noddsay.Motion
{
    public sealed class CameraShadow
    {
        public const int MaxCandidates = 2;
        public const string BaselineName = "지금 기준";
        static readonly CultureInfo k_Inv = CultureInfo.InvariantCulture;

        sealed class Req
        {
            public int Slot;
            public Team Team;
            public double At, Window;
            public string Key;
            public bool LiveHit;
        }

        sealed class Group
        {
            public string Motion, Target;
            public int TargetId, Asked, Ok, TimedOut, Cancelled;
            public readonly List<double> Ms = new();
        }

        public readonly string Name;
        public readonly MoveThresholds Thresholds;
        readonly CameraMotionCore m_Core;
        readonly Dictionary<int, Req> m_Open = new();
        readonly Dictionary<string, Group> m_Groups = new();
        readonly List<Group> m_Order = new();
        readonly double[] m_OffOn = new double[MoveRules.KindCount + 1]; // [KindCount] = 탈출 X
        readonly double[] m_FwdSec = new double[4], m_FwdSince = new double[4];
        readonly bool[] m_Fwd = new bool[4];
        double m_Now, m_LastFrame = double.NaN;
        int m_TeamX, m_TeamEagle;

        /// <summary>로그 줄 본문(예: "GES,12,1,Eagle"). 부르는 쪽이 "SHADOW,번호," 를 붙인다.</summary>
        public Action<string> Log;

        public CameraShadow(string name, MoveThresholds thresholds, RowingModel model)
        {
            Name = name;
            Thresholds = thresholds ?? MoveThresholds.Default;
            m_Core = new CameraMotionCore(model, () => m_Now, Thresholds);
            m_Core.SetRound(RoundState.Start);
            m_Core.GestureDetected += e =>
            {
                Log?.Invoke("GES," + e.requestId + "," + e.playerSlot + "," + e.motionCode);
                if (!m_Open.TryGetValue(e.requestId, out var r)) return;
                m_Open.Remove(e.requestId);
                var g = m_Groups[r.Key];
                var ms = m_Now - r.At;
                if (ms <= r.Window) { g.Ok++; g.Ms.Add(ms); }
                else g.TimedOut++;
            };
            m_Core.TeamEscapeDetected += team => { m_TeamX++; Log?.Invoke("TEAMX," + ((int)team + 1)); };
            m_Core.TeamMotionDetected += (team, code) =>
            {
                if (code == MotionCode.Eagle) m_TeamEagle++;
                Log?.Invoke("TEAM," + ((int)team + 1) + "," + code);
            };
            m_Core.RowStateChanged += e =>
            {
                var i = e.playerSlot - 1;
                if (i < 0 || i > 3) return;
                if (m_Fwd[i]) m_FwdSec[i] += (m_Now - m_FwdSince[i]) / 1000;
                m_Fwd[i] = e.state == RowState.Forward;
                m_FwdSince[i] = m_Now;
            };
        }

        public CameraMotionCore Core => m_Core;

        // "이름: 기준=값; …" 줄들(# 주석)에서 후보를 최대 MaxCandidates개. 못 읽은 줄은 errors에.
        public static List<(string name, MoveThresholds thresholds)> ParseCandidates(string text, List<string> errors = null)
        {
            var list = new List<(string, MoveThresholds)>();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var colon = line.IndexOf(':');
                var name = colon > 0 ? line.Substring(0, colon).Trim() : line;
                var th = MoveThresholds.Parse(colon > 0 ? line.Substring(colon + 1) : line, out var err);
                if (th == null) { errors?.Add(name + " — " + err); continue; }
                if (th.Diff().Length == 0) { errors?.Add(name + " — 기본값과 같아요"); continue; }
                if (list.Count >= MaxCandidates) { errors?.Add(name + " — 후보는 " + MaxCandidates + "개까지"); continue; }
                list.Add((name, th));
            }
            return list;
        }

        public void Request(MotionRequest r, double nowMs)
        {
            if (r == null || r.motionCodes == null || r.motionCodes.Length == 0 || r.windowMs <= 0) return;
            m_Now = nowMs;
            var motion = string.Join("|", r.motionCodes);
            var target = r.playerSlot > 0 ? "slot" : "team";
            var targetId = r.playerSlot > 0 ? r.playerSlot : (int)r.team + 1;
            var key = motion + ":" + target + ":" + targetId;
            if (!m_Groups.TryGetValue(key, out var g))
            {
                g = new Group { Motion = motion, Target = target, TargetId = targetId };
                m_Groups[key] = g;
                m_Order.Add(g);
            }
            if (m_Open.TryGetValue(r.requestId, out var old)) Resolve(old);
            g.Asked++;
            m_Open[r.requestId] = new Req { Slot = r.playerSlot, Team = r.team, At = nowMs, Window = r.windowMs, Key = key };
            m_Core.Request(r);
        }

        // 실제 판정기가 잡은 요청(liveDetected)을 게임이 거두면 그림자에게는 거두지 않는다
        public void Cancel(int requestId, double nowMs, bool liveDetected)
        {
            m_Now = nowMs;
            if (!m_Open.TryGetValue(requestId, out var r)) return;
            if (liveDetected) { r.LiveHit = true; return; }
            m_Open.Remove(requestId);
            Resolve(r);
            m_Core.Cancel(requestId);
        }

        public void SetRound(RoundState state, double nowMs)
        {
            m_Now = nowMs;
            m_Core.SetRound(state);
            if (state == RoundState.Start) return;
            foreach (var r in m_Open.Values) Resolve(r);
            m_Open.Clear();
        }

        // 장면 하나: capturedAtMs = 카메라가 장면을 준 때, nowMs = 지금(요청 시계)
        public void Process(double capturedAtMs, double nowMs, SeatPose[] seats, double ar)
        {
            m_Now = nowMs;
            m_Core.Process(capturedAtMs, seats, ar, 0);
            var dt = double.IsNaN(m_LastFrame) ? 0 : Math.Min(capturedAtMs - m_LastFrame, 500) / 1000;
            m_LastFrame = capturedAtMs;
            List<int> expired = null;
            foreach (var kv in m_Open)
                if (nowMs - kv.Value.At > kv.Value.Window) (expired ??= new List<int>()).Add(kv.Key);
            if (expired != null)
                foreach (var id in expired)
                {
                    m_Groups[m_Open[id].Key].TimedOut++;
                    m_Open.Remove(id);
                }
            for (var slot = 1; slot <= 4; slot++)
            {
                if (m_Core.GetTracking(slot) != TrackingState.Tracked || Targeted(slot)) continue;
                var j = m_Core.Brain.Solo(slot);
                for (var k = 0; k < MoveRules.KindCount; k++) if (j.On[k]) m_OffOn[k] += dt;
                if (j.Escape) m_OffOn[MoveRules.KindCount] += dt;
            }
        }

        bool Targeted(int slot)
        {
            foreach (var r in m_Open.Values)
                if (r.Slot > 0 ? r.Slot == slot : MotionBrain.TeamOfSlot(slot) == (int)r.Team) return true;
            return false;
        }

        // 인식 없이 끝남: 창이 다 지났으면 시간 초과, 아니면 취소(경기 요약 CameraRaceStats와 같은 규칙)
        void Resolve(Req r)
        {
            var g = m_Groups[r.Key];
            if (m_Now - r.At >= r.Window - CameraRaceStats.CancelAsTimeoutMs) g.TimedOut++;
            else g.Cancelled++;
        }

        // 경기 끝: 걸려 있던 요청을 정리하고 요약용 JSON 객체 하나(한 줄)를 돌려준다
        public string End(double nowMs)
        {
            m_Now = nowMs;
            foreach (var r in m_Open.Values) Resolve(r);
            m_Open.Clear();
            for (var i = 0; i < 4; i++)
                if (m_Fwd[i]) { m_FwdSec[i] += (nowMs - m_FwdSince[i]) / 1000; m_Fwd[i] = false; }
            var sb = new StringBuilder();
            sb.Append("{\"name\":").Append(Quote(Name)).Append(",\"thresholds\":").Append(Quote(Thresholds.Diff()));
            sb.Append(",\"requests\":[");
            var first = true;
            foreach (var g in m_Order)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"motion\":").Append(Quote(g.Motion)).Append(",\"target\":").Append(Quote(g.Target)).Append(",\"targetId\":").Append(g.TargetId)
                    .Append(",\"asked\":").Append(g.Asked).Append(",\"recognized\":").Append(g.Ok).Append(",\"timedOut\":").Append(g.TimedOut)
                    .Append(",\"cancelled\":").Append(g.Cancelled).Append(",\"medianMs\":");
                if (g.Ms.Count == 0) sb.Append("null");
                else
                {
                    g.Ms.Sort();
                    sb.Append(Math.Round(CameraRaceStats.Quantile(g.Ms, 0.5)).ToString(k_Inv));
                }
                sb.Append('}');
            }
            sb.Append("],\"offRequestOnSec\":{");
            first = true;
            for (var k = 0; k < m_OffOn.Length; k++)
            {
                if (m_OffOn[k] < 0.05) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Quote(k < MoveRules.KindCount ? ((MoveKind)k).ToString() : "EscapeX")).Append(':').Append(m_OffOn[k].ToString("0.0", k_Inv));
            }
            sb.Append("},\"forwardSec\":[");
            for (var i = 0; i < 4; i++) sb.Append(i > 0 ? "," : "").Append(m_FwdSec[i].ToString("0.0", k_Inv));
            sb.Append("],\"teamEscapes\":").Append(m_TeamX).Append(",\"teamEagles\":").Append(m_TeamEagle).Append('}');
            return sb.ToString();
        }

        static string Quote(string v)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in v ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
