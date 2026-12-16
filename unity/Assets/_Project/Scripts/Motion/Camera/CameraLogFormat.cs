// 카메라 진단 로그의 관절 · 근접 점수 줄 형식(UnityEngine 없이 — 게임 기록(CameraMotionLog)과 재생 벤치(CameraLogReplay)가 같이 쓴다, S15P31A206-258).
// 영상 · 사진은 남기지 않는다. 관절 좌표도 판정에 쓰는 것만(2026-11-10 팀 합의):
//   2D 15개 = 코 · 두 눈(탈출 X와 눈 가리기를 가른다) · 어깨 · 팔꿈치 · 손목 · 검지 · 골반 · 무릎. 입 · 귀 · 눈꼬리는 뺀다.
//   3D 10개 = 어깨 · 팔꿈치 · 손목 · 골반 · 무릎(노 젓기 · 자리 거르기에 씀).
// 줄(두 번째 칸이 종류, 첫 칸은 다른 줄과 같은 경기 시각 초):
//   P     판정기에 장면 하나를 넣기 직전. P,ar(영상 세로 ÷ 가로),lag(장면을 받은 뒤 이 줄까지 ms — 판정기 장면 시각 = 줄 시각 - lag).
//         이어지는 J 줄이 그 장면의 사람들이고, 그 뒤 GES · ROW 등과 F 줄이 판정 결과다.
//   J     P 장면의 한 자리: J,자리,x,y,v × 15(영상 비율 × 10000, 보임 × 1000) 다음 wx,wy,wz × 10(3D 미터 × 1000 = mm). 사람이 없는 자리는 줄이 없다.
//   NEAR  요청이 끝날 때 대상 자리마다: NEAR,요청 번호,자리,동작,가장 높았던 동작 장면 비율(기준 0.3),가장 덜 모자란 조건의 여유,조건,값,>또는<,기준값
//         (여유 +면 그 조건은 맞음, -면 그만큼 모자람. 조건 이름은 MoveThresholds 필드 이름)
using System;
using System.Globalization;
using System.Text;

namespace Noddsay.Motion
{
    public static class CameraLogFormat
    {
        public static readonly int[] Points = { 0, 2, 5, 11, 12, 13, 14, 15, 16, 19, 20, 23, 24, 25, 26 };
        public static readonly int[] World = { 11, 12, 13, 14, 15, 16, 23, 24, 25, 26 };
        public static readonly int Columns = Points.Length * 3 + World.Length * 3; // 자리 칸 뒤 숫자 개수
        static readonly CultureInfo k_Inv = CultureInfo.InvariantCulture;

        static long Q(double v, double scale) => (long)Math.Round(v * scale);

        // J 줄 중 "자리," 뒤 숫자들
        public static void AppendJoints(StringBuilder sb, SeatPose s)
        {
            var first = true;
            foreach (var k in Points)
            {
                var p = s.landmarks[k];
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Q(p.x, 10000)).Append(',').Append(Q(p.y, 10000)).Append(',').Append(Q(p.visibility, 1000));
            }
            foreach (var k in World)
            {
                var w = s.world[k];
                sb.Append(',').Append(Q(w.x, 1000)).Append(',').Append(Q(w.y, 1000)).Append(',').Append(Q(w.z, 1000));
            }
        }

        // c[start..]의 J 숫자를 s에 채운다(나머지 관절은 0 · 보이지 않음). 칸이 모자라거나 숫자가 아니면 false.
        public static bool ParseJoints(string[] c, int start, SeatPose s)
        {
            if (c.Length - start < Columns) return false;
            Array.Clear(s.landmarks, 0, s.landmarks.Length);
            Array.Clear(s.world, 0, s.world.Length);
            var i = start;
            foreach (var k in Points)
            {
                if (!long.TryParse(c[i], NumberStyles.Integer, k_Inv, out var x) || !long.TryParse(c[i + 1], NumberStyles.Integer, k_Inv, out var y)
                    || !long.TryParse(c[i + 2], NumberStyles.Integer, k_Inv, out var v)) return false;
                s.landmarks[k] = new PoseLandmark { x = x / 10000.0, y = y / 10000.0, visibility = v / 1000.0 };
                i += 3;
            }
            foreach (var k in World)
            {
                if (!long.TryParse(c[i], NumberStyles.Integer, k_Inv, out var x) || !long.TryParse(c[i + 1], NumberStyles.Integer, k_Inv, out var y)
                    || !long.TryParse(c[i + 2], NumberStyles.Integer, k_Inv, out var z)) return false;
                s.world[k] = new Joint3(x / 1000.0, y / 1000.0, z / 1000.0);
                i += 3;
            }
            s.present = true;
            return true;
        }

        // 관절을 로그 정밀도로 맞춘다(게임이 쓴 값과 재생이 읽는 값이 같은지 시험할 때)
        public static void Quantize(SeatPose s)
        {
            foreach (var k in Points)
            {
                var p = s.landmarks[k];
                s.landmarks[k] = new PoseLandmark { x = Q(p.x, 10000) / 10000.0, y = Q(p.y, 10000) / 10000.0, visibility = Q(p.visibility, 1000) / 1000.0 };
            }
            foreach (var k in World)
            {
                var w = s.world[k];
                s.world[k] = new Joint3(Q(w.x, 1000) / 1000.0, Q(w.y, 1000) / 1000.0, Q(w.z, 1000) / 1000.0);
            }
        }

        public static string Ar(double ar) => ar.ToString("0.00000", k_Inv);
        public static string Lag(double ms) => Math.Max(0, ms).ToString("0.0", k_Inv);

        // F 줄 moves 칸: 켜진 혼자 동작(탈출 X 먼저), 없으면 "-"
        public static string Moves(MoveJudge j)
        {
            var sb = new StringBuilder();
            if (j.Escape) sb.Append("EscapeX");
            for (var k = 0; k < j.On.Length; k++)
                if (j.On[k]) sb.Append(sb.Length > 0 ? "|" : "").Append((MoveKind)k);
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        // 튜토리얼 노 젓기 지시(모션 인식 자동 개선 파이프라인, S15P31A206-284 · 288). 읽는 곳: CameraLogReplay.
        //   RREQ,자리,방향,창ms    지시 시작(방향 = Forward · Backward 그대로, 창 = 지시 최대 시간)
        //   RREQEND,자리,방향,끝   지시 끝(끝 = done · timeout · skip · cancel)
        public const string RowCueKind = "RREQ", RowCueEndKind = "RREQEND";
        public const string CueDone = "done", CueTimeout = "timeout", CueSkip = "skip", CueCancel = "cancel";
        public static string RowCue(int slot, RowState direction, int windowMs) => slot + "," + direction + "," + windowMs.ToString(k_Inv);
        public static string RowCueEnd(int slot, RowState direction, string end) => slot + "," + direction + "," + end;

        // PNEAR 줄 중 "PNEAR," 뒤: 요청 번호, 동작, 팀 비율 최댓값, 앞 자리, 그 사람 자기 몫 비율, 뒤 자리, 그 사람 자기 몫 비율
        // (자기 몫 비율 = 잡힌 장면 중 자기 몫이 맞은 장면, 한 번도 안 잡혔으면 빈칸). 자리는 작은 번호부터.
        public static string PairNear(int requestId, CameraMotionCore.PairNear n)
        {
            string Part(int part, int tracked) => tracked > 0 ? (part / (double)tracked).ToString("0.00", k_Inv) : "";
            var a = n.SlotA + "," + Part(n.PartA, n.TrackedA);
            var b = n.SlotB + "," + Part(n.PartB, n.TrackedB);
            return requestId + "," + n.Code + "," + n.Share.ToString("0.00", k_Inv) + "," + (n.SlotA < n.SlotB ? a + "," + b : b + "," + a);
        }

        // NEAR 줄 중 "NEAR," 뒤
        public static string Near(int requestId, int slot, CameraMotionCore.SeatNear n)
        {
            var sb = new StringBuilder();
            sb.Append(requestId).Append(',').Append(slot).Append(',').Append(n.Code).Append(',').Append(n.Share.ToString("0.00", k_Inv)).Append(',');
            if (n.Best.Known)
                sb.Append(n.Best.Slack.ToString("0.000", k_Inv)).Append(',').Append(n.Best.Cond).Append(',').Append(n.Best.Value.ToString("0.000", k_Inv))
                    .Append(',').Append(n.Best.Above ? '>' : '<').Append(',').Append(n.Best.Threshold.ToString("0.###", k_Inv));
            else sb.Append(",,,,");
            return sb.ToString();
        }
    }
}
