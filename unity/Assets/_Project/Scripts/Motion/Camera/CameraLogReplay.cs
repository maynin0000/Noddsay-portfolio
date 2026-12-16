// 카메라 로그 재생 벤치(UnityEngine 없이, S15P31A206-258). 경기 로그의 P · J 줄(판정 직전 관절)을 실제 판정기(CameraMotionCore)에 다시 넣고,
// 로그에 적힌 게임 요청(REQ · CANCEL · ROUND)도 같은 순서 · 시각으로 다시 준다.
//   · 지금 기준(Default)으로 돌리면 게임이 낸 판정(F 줄 moves · 노 젓기 · 잡힘, GES, TEAMX · TEAM)과 얼마나 같은지(일치율)를 잰다.
//     관절을 로그 정밀도(영상 1/10000 · 1mm)로 줄여 남겨서 기준 바로 근처 장면은 드물게 갈릴 수 있다. 경기 로그는 판정기를 처음부터 켜지 않아(출발 전부터 돌던 상태)
//     첫 3초는 비교하지 않는다.
//   · 다른 기준(MoveThresholds)으로 돌리면 같은 경기에서 요청이 몇 번 더 잡히고, 요청이 없을 때 동작이 얼마나 더 켜지고(오인식 의심), 노 젓기가 얼마나 바뀌는지 본다.
//     게임 반응(요청을 잡은 뒤 다음 요청 등)은 로그 그대로라 기준이 바뀌어도 게임 흐름은 다시 만들지 않는다.
//   · 튜토리얼 노 젓기 지시(RREQ · RREQEND 줄, 모션 인식 자동 개선 파이프라인)가 있으면 지시 구간마다 판정기가 지시한 방향 · 반대 · 안 함 · 못 봄이었던
//     시간을 잰다(노 젓기 모델 비교의 정답). 경기 노 젓기 지표(RaceForwardSec · RaceBackwardSec · RowFlips)는 지시 구간과 그 뒤 InstructionTailMs를 뺀다.
// P · J 줄이 없는 예전 로그(S15P31A206-258 전)는 다시 돌릴 수 없다(HasJoints = false).
// RACE,begin 줄이 있으면 RACE,begin ~ RACE,end 사이만 읽는다: 로컬 사본(Logs/camera/camera-*.csv)은 카메라 모듈이 켜진 때부터 한 파일이라
// 출발 전(자리 O 확인 요청 · 노 젓기 지시 화면)과 끝난 뒤 장면이 같이 있는데, 서버 사본은 출발부터라 로컬 숫자를 서버와 같게 맞춘다.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Noddsay.Motion
{
    public sealed class CameraLogReplay
    {
        public const double WarmupMs = 3000;

        public sealed class Request
        {
            public int Id, Slot;
            public Team Team;
            public string Codes;
            public double AtMs, WindowMs;
            public double? LoggedMs, ReplayMs; // 요청부터 감지까지(로그 GES · 다시 돌린 판정기), 못 잡으면 null
            public bool LoggedCancelled;        // 게임이 창이 끝나기 전에 거둠(취소)
            public readonly List<(int slot, CameraMotionCore.SeatNear near)> Near = new();
            public bool Counted => !(LoggedCancelled && LoggedMs == null); // 성공률 분모(취소 제외)
        }

        // 튜토리얼 노 젓기 지시 하나: RREQ,자리,방향,창ms … RREQEND,자리,방향,끝(done · timeout · skip · cancel). 끝 줄이 없으면 창이 끝날 때까지.
        public sealed class RowInstruction
        {
            public int Slot;
            public RowState Dir;
            public double AtMs, WindowMs, EndMs = double.NaN;
            public string End = "";            // RREQEND 끝 칸, 다음 지시로 바뀌면 "replaced", 로그가 먼저 끝나면 ""
            public double Sec, CorrectSec, OppositeSec, NoneSec, LostSec; // 채점 구간(지시 + InstructionSettleMs ~ 끝)의 판정별 시간(초)
            public double Until => double.IsNaN(EndMs) ? AtMs + WindowMs : Math.Min(EndMs, AtMs + WindowMs);
        }

        public const double InstructionSettleMs = 1000; // 지시 뒤 사람이 따라 하고 판정이 따라오는 시간(채점에서 뺌)
        public const double InstructionTailMs = 2000;   // 지시가 끝난 뒤 이만큼은 경기 노 젓기 지표에서 뺌

        public sealed class Result
        {
            public string EventId = "", ClientVersion = "", MapId = "", Thresholds = "";
            public bool HasJoints;
            public int Frames, Compared, MovesSame, RowSame, TrackSame;
            public int LoggedTeamX, ReplayTeamX, LoggedTeamEagle, ReplayTeamEagle;
            public double Seconds;
            public readonly List<Request> Requests = new();
            public readonly double[] ForwardSec = new double[4], BackwardSec = new double[4];
            public double RaceForwardSec, RaceBackwardSec; // 장면마다 센 전진 · 후진 시간(네 자리 합, 노 젓기 지시 구간 빼고)
            public readonly List<RowInstruction> RowInstructions = new();
            // 노 젓기 뒤집힘(자동 개선 파이프라인의 노 젓기 이상 신호): 앞 → 뒤 또는 뒤 → 앞으로 바뀌었는데 직전 방향이 시작된 지 FlipMs도 안 됨(사이 멈춤 포함).
            // 노 젓기 지시 구간에서 바뀐 것은 세지 않는다.
            public int RowFlips;
            // 요청이 걸리지 않은 자리에서 그 동작이 켜져 있던 시간(초) — 오인식 의심. [0..KindCount) = MoveKind, [KindCount] = 탈출 X
            public readonly double[] OffRequestOnSec = new double[MoveRules.KindCount + 1];
            public readonly List<string> Mismatches = new(); // 처음 몇 개만(디버깅)
        }

        static readonly CultureInfo k_Inv = CultureInfo.InvariantCulture;

        // text: 경기 로그 전체(#meta · 헤더 포함, 개발용 기록이면 # 주석 줄). thresholds: null = 게임 기본값.
        public static Result Run(string text, RowingModel model, MoveThresholds thresholds = null)
        {
            var r = new Result { Thresholds = thresholds?.Diff() ?? "" };
            var now = 0.0;
            var core = new CameraMotionCore(model, () => now, thresholds);
            core.SetRound(RoundState.Start); // 경기 로그는 출발(판 Start) 뒤부터 쓴다
            var requests = new Dictionary<int, Request>();
            var active = new Dictionary<int, (Request req, double until)>(); // 요청이 걸린 자리(오인식 의심 시간에서 뺌)
            var rowSince = new double[4];
            var rowState = new RowState[4];
            var lastDir = new RowState[4];   // 마지막 앞 · 뒤 방향(멈춤은 건너뜀)과 그 방향이 시작된 때
            var lastDirAt = new double[4];
            double frameMs = 0, frameClock = 0, frameAr = 9.0 / 16, firstMs = double.NaN, lastFrameMs = double.NaN;
            var inRace = text.IndexOf(",RACE,begin", StringComparison.Ordinal) < 0; // RACE 줄이 없으면 전부 경기
            double spanFirstMs = double.NaN, raceMs = 0;
            var afterGap = false;
            void EndSpan()
            {
                if (!double.IsNaN(spanFirstMs) && !double.IsNaN(lastFrameMs)) raceMs += lastFrameMs - spanFirstMs;
                spanFirstMs = double.NaN;
                afterGap = true;
            }
            RowInstruction Latest(int slot)
            {
                for (var k = r.RowInstructions.Count - 1; k >= 0; k--)
                    if (r.RowInstructions[k].Slot == slot) return r.RowInstructions[k];
                return null;
            }
            bool Instructed(int slot, double at)
            {
                var q = Latest(slot);
                return q != null && at >= q.AtMs && at <= q.Until + InstructionTailMs;
            }
            core.GestureDetected += e =>
            {
                if (requests.TryGetValue(e.requestId, out var q) && q.ReplayMs == null) q.ReplayMs = now - q.AtMs;
                active.Remove(e.requestId);
            };
            core.TeamEscapeDetected += _ => r.ReplayTeamX++;
            core.TeamMotionDetected += (_, c) => { if (c == MotionCode.Eagle) r.ReplayTeamEagle++; };
            core.RequestNear += (id, slot, n) => { if (requests.TryGetValue(id, out var q)) q.Near.Add((slot, n)); };
            core.RowStateChanged += e =>
            {
                var i = e.playerSlot - 1;
                if (i < 0 || i > 3) return;
                AddRow(r, i, rowState[i], (now - rowSince[i]) / 1000);
                if (e.state != RowState.None)
                {
                    if (lastDir[i] != RowState.None && lastDir[i] != e.state && now - lastDirAt[i] < FlipMs && !Instructed(e.playerSlot, frameMs)) r.RowFlips++;
                    if (lastDir[i] != e.state) { lastDir[i] = e.state; lastDirAt[i] = now; }
                }
                rowState[i] = e.state;
                rowSince[i] = now;
            };

            var seats = new SeatPose[MotionBrain.Seats];
            for (var i = 0; i < seats.Length; i++) seats[i] = new SeatPose();
            var open = false;

            void Flush()
            {
                if (!open) return;
                open = false;
                now = frameClock; // 게임처럼: 요청 시계는 판정하는 지금, 장면 시각은 카메라가 장면을 준 때(P 시각 - lag)
                core.Process(frameMs, seats, frameAr, 0);
                r.Frames++;
                if (double.IsNaN(firstMs)) firstMs = frameMs;
                if (double.IsNaN(spanFirstMs)) spanFirstMs = frameMs;
                var dt = double.IsNaN(lastFrameMs) || afterGap ? 0 : Math.Min(frameMs - lastFrameMs, 500) / 1000;
                afterGap = false;
                lastFrameMs = frameMs;
                foreach (var kv in new List<KeyValuePair<int, (Request req, double until)>>(active))
                    if (frameMs > kv.Value.until) active.Remove(kv.Key);
                for (var slot = 1; slot <= 4; slot++)
                {
                    if (core.GetTracking(slot) != TrackingState.Tracked || Targeted(active, slot)) continue;
                    var j = core.Brain.Solo(slot);
                    for (var k = 0; k < MoveRules.KindCount; k++) if (j.On[k]) r.OffRequestOnSec[k] += dt;
                    if (j.Escape) r.OffRequestOnSec[MoveRules.KindCount] += dt;
                }
                for (var slot = 1; slot <= 4; slot++)
                {
                    var state = rowState[slot - 1];
                    var q = Latest(slot);
                    if (q != null && frameMs >= q.AtMs + InstructionSettleMs && frameMs <= q.Until)
                    {
                        q.Sec += dt;
                        if (core.GetTracking(slot) != TrackingState.Tracked) q.LostSec += dt;
                        else if (state == q.Dir) q.CorrectSec += dt;
                        else if (state == RowState.None) q.NoneSec += dt;
                        else q.OppositeSec += dt;
                    }
                    if (Instructed(slot, frameMs)) continue;
                    if (state == RowState.Forward) r.RaceForwardSec += dt;
                    else if (state == RowState.Backward) r.RaceBackwardSec += dt;
                }
            }

            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line.StartsWith("#meta ", StringComparison.Ordinal)) { ReadMeta(line.Substring(6), r); continue; }
                if (line[0] == '#' || line.StartsWith("t,", StringComparison.Ordinal)) continue;
                var c = line.Split(',');
                if (c.Length < 2 || !double.TryParse(c[0], NumberStyles.Float, k_Inv, out var t)) continue;
                var ms = t * 1000;
                var kind = c[1];
                if (kind == "RACE")
                {
                    Flush();
                    if (c.Length > 2 && c[2] == "begin") inRace = true;
                    else if (c.Length > 2 && c[2] == "end" && inRace) { EndSpan(); inRace = false; }
                    continue;
                }
                if (!inRace) continue;
                if (kind == "J")
                {
                    if (open && c.Length > 2 && int.TryParse(c[2], out var js) && js >= 1 && js <= 4)
                        CameraLogFormat.ParseJoints(c, 3, seats[MotionBrain.TileOfSlot(js)]);
                    continue;
                }
                Flush();
                switch (kind)
                {
                    case "P":
                        r.HasJoints = true;
                        open = true;
                        frameClock = ms;
                        frameMs = ms - (c.Length > 3 && double.TryParse(c[3], NumberStyles.Float, k_Inv, out var lag) ? lag : 0);
                        frameAr = c.Length > 2 && double.TryParse(c[2], NumberStyles.Float, k_Inv, out var ar) ? ar : frameAr;
                        foreach (var s in seats) s.present = false;
                        break;
                    case "F":
                        if (!r.HasJoints || r.Frames == 0 || ms - firstMs < WarmupMs || c.Length < 13 || !int.TryParse(c[2], out var fs) || fs < 1 || fs > 4) break;
                        r.Compared++;
                        var moves = CameraLogFormat.Moves(core.Brain.Solo(fs));
                        if (moves == c[12]) r.MovesSame++;
                        else if (r.Mismatches.Count < 20) r.Mismatches.Add($"{c[0]} {fs}P moves 로그 {c[12]} · 재생 {moves}");
                        if (core.Brain.Row(fs).ToString() == c[6]) r.RowSame++;
                        if (core.GetTracking(fs).ToString() == c[5]) r.TrackSame++;
                        break;
                    case "REQ":
                        if (c.Length < 7 || !int.TryParse(c[2], out var id) || !int.TryParse(c[3], out var slot)) break;
                        var codes = new List<MotionCode>();
                        foreach (var name in c[5].Split('|'))
                            if (Enum.TryParse<MotionCode>(name, out var code)) codes.Add(code);
                        if (codes.Count == 0 || !Enum.TryParse<Team>(c[4], out var team) || !double.TryParse(c[6], NumberStyles.Float, k_Inv, out var win)) break;
                        now = ms;
                        var q = new Request { Id = id, Slot = slot, Team = team, Codes = c[5], AtMs = ms, WindowMs = win };
                        requests[id] = q;
                        r.Requests.Add(q);
                        active[id] = (q, ms + win + 500);
                        core.Request(new MotionRequest { requestId = id, playerSlot = slot, team = team, motionCodes = codes.ToArray(), windowMs = (int)win });
                        break;
                    case "CANCEL":
                        if (c.Length < 4 || !int.TryParse(c[2], out var cid)) break;
                        now = ms;
                        if (requests.TryGetValue(cid, out var cq) && cq.LoggedMs == null && double.TryParse(c[3], NumberStyles.Float, k_Inv, out var age) && age < cq.WindowMs - CameraRaceStats.CancelAsTimeoutMs)
                            cq.LoggedCancelled = true;
                        active.Remove(cid);
                        core.Cancel(cid);
                        break;
                    case "ROUND":
                        now = ms;
                        if (c.Length > 2 && Enum.TryParse<RoundState>(c[2], out var round)) core.SetRound(round);
                        break;
                    case "RREQ":
                        if (c.Length < 5 || !int.TryParse(c[2], out var rs) || rs < 1 || rs > 4 || !Enum.TryParse<RowState>(c[3], out var rdir) || rdir == RowState.None
                            || !double.TryParse(c[4], NumberStyles.Float, k_Inv, out var rwin)) break;
                        var prev = Latest(rs);
                        if (prev != null && double.IsNaN(prev.EndMs) && ms <= prev.AtMs + prev.WindowMs) { prev.EndMs = ms; prev.End = "replaced"; }
                        r.RowInstructions.Add(new RowInstruction { Slot = rs, Dir = rdir, AtMs = ms, WindowMs = rwin });
                        break;
                    case "RREQEND":
                        if (c.Length < 5 || !int.TryParse(c[2], out var es)) break;
                        var open1 = Latest(es);
                        if (open1 != null && double.IsNaN(open1.EndMs) && open1.Dir.ToString() == c[3]) { open1.EndMs = ms; open1.End = c[4]; }
                        break;
                    case "GES":
                        if (c.Length > 2 && int.TryParse(c[2], out var gid) && requests.TryGetValue(gid, out var gq) && gq.LoggedMs == null) gq.LoggedMs = ms - gq.AtMs;
                        break;
                    case "TEAMX":
                        r.LoggedTeamX++;
                        break;
                    case "TEAM":
                        if (c.Length > 3 && c[3] == "Eagle") r.LoggedTeamEagle++;
                        break;
                }
            }
            Flush();
            if (!double.IsNaN(lastFrameMs))
            {
                now = lastFrameMs;
                for (var i = 0; i < 4; i++) AddRow(r, i, rowState[i], (now - rowSince[i]) / 1000);
                EndSpan();
                r.Seconds = raceMs / 1000;
            }
            foreach (var q in r.RowInstructions)
                if (double.IsNaN(q.EndMs)) q.EndMs = double.IsNaN(lastFrameMs) ? q.AtMs : Math.Min(q.AtMs + q.WindowMs, lastFrameMs);
            core.SetRound(RoundState.End); // 아직 걸린 요청의 근접 점수를 낸다
            return r;
        }

        public const double FlipMs = 1000;

        static void AddRow(Result r, int i, RowState state, double sec)
        {
            if (state == RowState.Forward) r.ForwardSec[i] += sec;
            else if (state == RowState.Backward) r.BackwardSec[i] += sec;
        }

        static bool Targeted(Dictionary<int, (Request req, double until)> active, int slot)
        {
            foreach (var a in active.Values)
                if (a.req.Slot > 0 ? a.req.Slot == slot : MotionBrain.TeamOfSlot(slot) == (int)a.req.Team) return true;
            return false;
        }

        static void ReadMeta(string json, Result r)
        {
            object parsed;
            try { parsed = MiniJson.Parse(json); } catch (Exception) { return; }
            if (parsed is not Dictionary<string, object> m) return;
            r.EventId = m.TryGetValue("eventId", out var e) ? e as string ?? "" : "";
            r.ClientVersion = m.TryGetValue("clientVersion", out var v) ? v as string ?? "" : "";
            r.MapId = m.TryGetValue("mapId", out var map) ? map as string ?? "" : "";
        }
    }
}
