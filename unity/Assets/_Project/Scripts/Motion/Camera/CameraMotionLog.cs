// 카메라 인식 기록. 같은 줄 형식으로 두 가지를 쓴다. 영상 · 사진은 남기지 않는다. 관절 좌표는 판정에 쓰는 것만 P · J 줄로 남긴다
// (2026-11-10 팀 합의, S15P31A206-258 — 얼굴은 코 · 두 눈만, 형식은 CameraLogFormat).
//   개발용(에디터 · 개발 빌드): 카메라 모듈이 켜질 때마다 파일 하나를 열어 꺼질 때까지.
//          에디터: 프로젝트 Logs/camera/camera-날짜-시각.csv (Logs는 git 제외), 빌드: Application.persistentDataPath/camera-logs/.
//   경기용(로그인한 계정이 있으면 늘, 출시 빌드 포함): 경기 출발 ~ 끝 한 파일. 첫 줄 #meta {"schema":1,"eventId":…}(서버 camera-logs schema 1),
//          둘째 줄 헤더, t = 경기 출발부터 초. 끝나면 CameraLogUploader가 gzip으로 서버에 보낸다(docs/api/camera-logs.md).
// 시각은 Stopwatch로 잰다(에디터에서 플레이를 끌 때 Time.realtimeSinceStartup이 되돌아가 마지막 줄이 음수로 찍히던 문제).
// 줄 종류(두 번째 칸):
//   F      장면마다 자리별: 잡힘, 거르기 판정, 자리 상태, 노 젓기 판정, 숙이기 조건(코 > -0.3 · 몸통/어깨 < 1) 맞음, 코, 몸통/어깨, 거리 척도, 서 있는 정도, 켜진 동작,
//          노 젓기 확률(앞 · 뒤 · 안 함, 6:4로 섞은 값)과 움직임 크기(손 위아래 SDY · 3D 앞뒤 SDZ, 어깨너비 단위; 판정기는 SDY > 0.08 또는 SDZ > 0.04일 때만 젓기로 봄),
//          웃음 점수(FER+ 행복 확률 0~1, 0.2초마다 새로 매긴 마지막 값, 얼굴을 못 봤거나 플레이어가 아니면 빈칸)
//   MARK   개발용 시험 표시(가만히 · 앞으로 젓기 등, 시험 패널에서 누름)
//   REQ    게임이 요청한 동작(요청 번호, 자리 · 0이면 팀, 팀, 동작, 창 ms) · GES 감지해 보낸 동작
//   CANCEL 게임이 요청을 거둠(요청 번호, 요청부터 ms — 창 ms 이상이면 시간 초과, GES 바로 뒤면 성공해서 거둔 것)
//   TRK    자리 상태 바뀜 · ROW 노 젓기 상태 바뀜 · ROUND 판 상태 · LOST 추적기가 사람을 놓침 · HL 웃음 하이라이트
//   TEAMX  요청 없는 팀 탈출 X(팀 1 · 2) · TEAM 요청 없는 팀 동작(팀 1 · 2, 동작 — 지금은 아이템 쓰는 독수리, S15P31A206-250)
//   RACE   경기 출발(begin) · 끝(end,completed|aborted)
//   P · J  판정기에 넣기 직전의 장면(P,영상 비율)과 사람마다 관절 좌표(J,자리,…). 장면 하나는 P · J → (그 장면 판정에서 생긴 GES · ROW 등) → F 순서
//   NEAR   요청이 끝날 때 대상 자리마다 요청 동작에 가장 가까웠던 정도(동작 장면 비율 최댓값, 가장 덜 모자란 조건 · 값 · 기준값)
//   DET    사람 찾기를 돌릴 때마다(새로 찾기 · 뒷사람으로 걸러 다시 찾기): 자리, 후보 수, 칸 몫 안 후보 수, 고른 사람 크기 · 점수, 점수 1등 크기 · 점수, 다르게 골랐나(S15P31A206-266)
//   OWN    자리 주인 판단(등록 · 보류 · 거절 · 교대 …): 자리, 종류, 까닭, 어깨 가운데 x · 엉덩이 y, 거리 척도 ÷ 주인 기준, 주인 옷 색 겹침(S15P31A206-268)
//   ITEM   팀 아이템 보유가 바뀜(경기 중만): 팀 1 · 2, start · roll · got · used · set, 아이템, 보유(오래된 것부터 | 구분, 없으면 -) — 독수리는 아이템이 있을 때만 의미(CameraItemWatch)
//   PROT   숙이기 보호(위 가림): 자리, start,까닭(turn · reject · recheck) 또는 끝난 방식(release · timeout · stand · refind · fails),보호한 ms,해제 검사 수,못 푼 까닭=수|…
//   PNEAR  두 사람 동작 요청이 끝날 때: 요청 번호, 동작, 팀 비율 최댓값, 자리 · 그 사람 자기 몫 비율 ×2(작은 자리부터, 잡힌 장면 기준) — 누가 자기 몫을 못 했나
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace Noddsay.Motion
{
    public sealed class CameraMotionLog : IDisposable
    {
        public const string Header = "t,kind,slot,present,verdict,tracking,row,bowHit,nose,torso,scale,upright,moves,pFwd,pBack,pNone,sdy,sdz,smile";

        readonly Stopwatch m_Clock = Stopwatch.StartNew();
        readonly StringBuilder m_Sb = new();
        StreamWriter m_Dev, m_Race;
        double m_RaceStart;

        public string Path { get; }            // 개발용 파일(에디터 · 개발 빌드), 없으면 null
        public string RacePath { get; private set; } // 지금 쓰는 경기용 파일, 없으면 null
        public bool Writing => m_Dev != null || m_Race != null;

        CameraMotionLog(string devPath)
        {
            Path = devPath;
            if (devPath == null) return;
            m_Dev = new StreamWriter(devPath, false, new UTF8Encoding(false)) { AutoFlush = false };
            m_Dev.WriteLine("# noddsay 카메라 인식 기록 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (t = 이 시각부터 초)");
            m_Dev.WriteLine(Header);
        }

        // 늘 만든다. 개발용 파일은 에디터 · 개발 빌드에서만 연다(못 열면 경기용만).
        public static CameraMotionLog Open()
        {
            string path = null;
            if (Application.isEditor || UnityEngine.Debug.isDebugBuild)
            {
                try
                {
                    var dir = Application.isEditor
                        ? System.IO.Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Logs", "camera")
                        : System.IO.Path.Combine(Application.persistentDataPath, "camera-logs");
                    Directory.CreateDirectory(dir);
                    path = System.IO.Path.Combine(dir, "camera-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
                    return new CameraMotionLog(path);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("CameraMotionLog: 기록 파일을 못 열었어요 " + e.Message);
                }
            }
            return new CameraMotionLog(null);
        }

        // 튜토리얼 노 젓기 지시 기록(S15P31A206-284): 개발용과 같은 형식의 로컬 파일(최근 5개만, 에디터 Logs/camera/tutorial · 빌드 persistentDataPath/camera-logs/tutorial).
        // 서버로 보낼 사본은 BeginRace(경로, null)로 따로 연다 — #meta는 경기 ID를 안 뒤에 CameraLogUploader가 앞에 붙인다.
        public static CameraMotionLog OpenTutorial(string directory = null)
        {
            try
            {
                var root = Application.isEditor
                    ? System.IO.Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Logs", "camera")
                    : System.IO.Path.Combine(Application.persistentDataPath, "camera-logs");
                var dir = Directory.CreateDirectory(directory ?? System.IO.Path.Combine(root, "tutorial"));
                var files = dir.GetFiles("rowing-*.csv");
                Array.Sort(files, (a, b) => string.CompareOrdinal(b.Name, a.Name));
                for (int i = 4; i < files.Length; i++)
                    try { files[i].Delete(); } catch (IOException) { }
                return new CameraMotionLog(System.IO.Path.Combine(dir.FullName,
                    $"rowing-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.csv"));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("CameraMotionLog: 튜토리얼 기록을 열 수 없어요 " + e.Message);
                return new CameraMotionLog(null);
            }
        }

        double Seconds => m_Clock.Elapsed.TotalSeconds;
        static string F3(double v) => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);

        // 경기용 파일을 연다. metaJson: 서버 schema 1 #meta(한 줄 JSON). 못 열면 false(게임은 그대로).
        // metaJson이 null이면 #meta · 헤더 없이 줄만 쓴다(튜토리얼: 보낼 때 CameraLogUploader가 #meta · 헤더를 앞에 붙임).
        public bool BeginRace(string path, string metaJson)
        {
            EndRace();
            try
            {
                m_Race = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
                if (metaJson != null)
                {
                    m_Race.WriteLine("#meta " + metaJson);
                    m_Race.WriteLine(Header);
                }
                m_RaceStart = Seconds;
                RacePath = path;
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("CameraMotionLog: 경기 기록 파일을 못 열었어요 " + e.Message);
                m_Race?.Dispose();
                m_Race = null;
                return false;
            }
        }

        // 경기용 파일을 닫는다. 닫은 파일 경로(없었으면 null)
        public string EndRace()
        {
            var path = RacePath;
            if (m_Race != null)
            {
                try { m_Race.Flush(); m_Race.Dispose(); } catch (Exception) { }
                m_Race = null;
            }
            RacePath = null;
            return path;
        }

        // 사본(경기용 · 지시 기록 파일)에만 쓰고 개발용 파일에는 안 쓴다: 노 젓기 지시 줄(RREQ · RREQEND · TUTORIAL)은
        // 따로 남기는 지시 기록(Logs/camera/camera-tutorial-*.csv)에만 있게 — 개발용 camera-*.csv와 겹쳐 두 번 세지 않게
        public void CopyEvent(string kind, string rest)
        {
            if (m_Race != null) m_Race.WriteLine(F3(Seconds - m_RaceStart) + "," + kind + "," + rest);
        }

        public void Event(string kind, string rest)
        {
            var now = Seconds;
            if (m_Dev != null) m_Dev.WriteLine(F3(now) + "," + kind + "," + rest);
            if (m_Race != null) m_Race.WriteLine(F3(now - m_RaceStart) + "," + kind + "," + rest);
        }

        // 판정기에 넣기 직전의 장면: P 줄(영상 비율) + 사람이 있는 자리마다 J 줄(관절 좌표, CameraLogFormat). 재생 벤치가 이 줄로 판정을 다시 돌린다.
        // lagMs: 장면을 받은 때부터 지금까지(사람 찾기에 든 시간) — 재생은 P 시각에서 이만큼 빼서 판정기와 같은 장면 시각을 쓴다
        public void Input(SeatPose[] seats, double ar, double lagMs)
        {
            if (!Writing) return;
            var now = Seconds;
            WriteBoth(now, ",P," + CameraLogFormat.Ar(ar) + "," + CameraLogFormat.Lag(lagMs));
            if (seats == null) return;
            for (var slot = 1; slot <= 4; slot++)
            {
                var s = seats[MotionBrain.TileOfSlot(slot)];
                if (s == null || !s.present) continue;
                m_Sb.Clear();
                m_Sb.Append(",J,").Append(slot).Append(',');
                CameraLogFormat.AppendJoints(m_Sb, s);
                WriteBoth(now, m_Sb.ToString());
            }
        }

        void WriteBoth(double now, string body)
        {
            if (m_Dev != null) m_Dev.WriteLine(F3(now) + body);
            if (m_Race != null) m_Race.WriteLine(F3(now - m_RaceStart) + body);
        }

        // 장면 하나: 자리마다 한 줄(사람이 없는 자리도 판정 · 상태는 남긴다)
        public void Frame(CameraMotionCore core, SeatPose[] seats, double ar, float[] smile = null)
        {
            if (!Writing) return;
            var now = Seconds;
            var devT = F3(now);
            var raceT = F3(now - m_RaceStart);
            for (var slot = 1; slot <= 4; slot++)
            {
                var tile = MotionBrain.TileOfSlot(slot);
                var s = seats[tile];
                m_Sb.Clear();
                m_Sb.Append(",F,").Append(slot).Append(',').Append(s != null && s.present ? 1 : 0).Append(',')
                    .Append(core.Gate.Verdict[tile]).Append(',').Append(core.GetTracking(slot)).Append(',').Append(core.Brain.Row(slot)).Append(',');
                if (s != null && s.present)
                {
                    var b = MoveRules.Body(s.landmarks, ar);
                    var hit = b.nose.y > MoveRules.BowNose && b.torso < MoveRules.BowTorso;
                    m_Sb.Append(hit ? 1 : 0).Append(',').Append(b.nose.y.ToString("0.00")).Append(',').Append(b.torso.ToString("0.00")).Append(',')
                        .Append(core.Gate.Size(tile).ToString("0.000")).Append(',').Append(core.Gate.Upright(tile).ToString("0.00")).Append(',');
                }
                else m_Sb.Append(",,,,,");
                m_Sb.Append(CameraLogFormat.Moves(core.Brain.Solo(slot)));
                var rj = core.Brain.RowJudge(slot);
                m_Sb.Append(',').Append(rj.LastFwd.ToString("0.00")).Append(',').Append(rj.LastBack.ToString("0.00")).Append(',').Append(rj.LastNone.ToString("0.00"))
                    .Append(',').Append(rj.LastSdy.ToString("0.000")).Append(',').Append(rj.LastSdz.ToString("0.000")).Append(',');
                if (smile != null && smile[tile] >= 0) m_Sb.Append(smile[tile].ToString("0.00"));
                var body = m_Sb.ToString();
                if (m_Dev != null) m_Dev.WriteLine(devT + body);
                if (m_Race != null) m_Race.WriteLine(raceT + body);
            }
        }

        public void Flush()
        {
            try { m_Dev?.Flush(); m_Race?.Flush(); } catch (Exception) { }
        }

        public void Dispose()
        {
            EndRace();
            try { m_Dev?.Flush(); m_Dev?.Dispose(); } catch (Exception) { }
            m_Dev = null;
        }
    }
}
