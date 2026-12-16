using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Noddsay.Motion;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Noddsay.Editor
{
    /// <summary>
    /// 카메라 로그 재생 벤치(S15P31A206-258). 운영 · 개발 경기 로그의 관절(P · J 줄)을 실제 판정기(CameraMotionCore)에 다시 넣는다.
    ///   1. 지금 기준으로 돌려 게임이 낸 판정과 같은지(일치율) — 벤치를 믿어도 되는지
    ///   2. 요청이 끝날 때 동작에 얼마나 가까웠나(근접 점수) — 놓친 요청이 어느 조건에서 얼마나 모자랐나
    ///   3. 후보 기준(Logs/camera-report/candidates.txt)으로 돌려 요청 성공 · 요청 없을 때 켜진 시간(오인식 의심) · 노 젓기가 어떻게 바뀌나
    /// 결과: replay.html(사람이 봄) + replay.json(자동 개선 파이프라인 ai/motion-improve가 읽음, 같은 데이터).
    /// 메뉴 실행과 배치 실행(RunBatch, docs/development/motion-auto-improve-plan.md)은 같은 Run(Options)을 쓴다.
    /// 경기 · 기준마다 결과를 로그 해시 + 판정기 버전(Scripts/Motion 코드 · 노 젓기 모델) + 기준값으로 캐시한다(Logs/camera-report/replay-cache).
    /// 후보 줄에 model=경로를 쓰면 다른 노 젓기 모델(rowing-model.json 형식)로도 다시 돌린다. 튜토리얼 노 젓기 지시(RREQ 줄)가 있는 로그는
    /// 지시 구간 채점(판정기가 지시한 방향이었던 시간)을 내고, 학습용 창 특징(게임과 같은 RowingFeatures)을 rowing-windows.json에 뽑는다.
    /// </summary>
    public static class CameraReplayBench
    {
        const string ModelPath = "Assets/_Project/Models/Motion/rowing-model.json";
        const string JudgeDir = "Assets/_Project/Scripts/Motion";
        const int StatsVersion = 3; // 아래 Stats 형식 · 세는 법이 바뀌면 올린다(캐시 무효)
        const int JsonSchema = 1;
        // 튜토리얼만 담은 로그(#meta mapId, 게임 담당과 정한 B안: 튜토리얼 로그를 경기 로그와 따로 올림)는 지시 채점 · 학습 창에만 쓰고
        // 경기 지표(요청 없을 때 켜짐 · 노 젓기 전진 · 후진 · 뒤집힘 · 분)에서는 뺀다.
        const string TutorialMap = "Tutorial";
        const long MaxLogBytes = 150L * 1024 * 1024; // 아주 긴 개발 기록(관절 줄 포함 시간당 약 80MB, 2시간쯤 넘는 것)은 건너뜀
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        const string DefaultCandidates =
@"# 재생 벤치 후보 기준(S15P31A206-258). 한 줄에 하나: 이름: 기준=값; 기준=값
# 기준 이름은 MoveThresholds 필드(= MoveRules 상수) 이름. 지금 값은 MoveRules.cs 참고. '#'으로 시작하면 무시.
# 예)
# 독수리 덜 벌려도: EagleSpread=1.5
# 독수리 손 높이 느슨하게: EagleLow=1.3
# 악어박수 입 덜 벌려도: CrocGap=0.5
# 숙이기 코 높이 느슨하게: BowNose=-0.45
# 켜지는 비율 낮게(모든 동작): Share=0.25
";

        /// <summary>실행 설정. 빈 칸은 메뉴와 같은 기본값.</summary>
        public sealed class Options
        {
            public string Root;              // 프로젝트 폴더(노 젓기 모델 · 판정기 코드). null = 지금 프로젝트
            public string OutDir;            // replay.html · replay.json. 기본 저장소 Logs/camera-report
            public string CandidatesPath;    // 후보 기준. 기본 <OutDir>/candidates.txt(없으면 예시를 만듦)
            public List<string> LogDirs;     // 로그 폴더(하위 폴더 포함). 기본 저장소 Logs/camera-report + <Root>/Logs/camera
            public List<string> FixedDirs;   // 고정 시험지 폴더(날짜 범위와 상관없이 늘 넣음)
            public string CacheDir;          // 기본 저장소 Logs/camera-report/replay-cache
            public string Since, Until;      // yyyy-MM-dd(포함). 이 범위 밖 경기는 뺌(고정 시험지는 빼지 않음)
            public bool UseCache = true;
            public bool Open;
        }

        // ---- 경기 하나 · 기준 하나의 결과(캐시 · html · json 모두 이것만 쓴다) ----

        [Serializable] public sealed class NearRec { public int slot; public double share; public bool known; public string cond; public double value, threshold, slack; public bool above; }
        [Serializable] public sealed class ReqRec { public int id, slot; public string codes; public bool counted, logged, replay; public double replayMs = -1; public List<NearRec> near = new(); }

        [Serializable] public sealed class InstrRec { public int slot; public string dir, end; public double atMs, sec, correctSec, oppositeSec, noneSec, lostSec; }

        [Serializable]
        public sealed class Stats
        {
            public int statsVersion;
            public string thresholds = "", model = "";
            public bool hasJoints;
            public string eventId = "", version = "", map = "";
            public int frames, compared, movesSame, rowSame, trackSame, loggedTeamX, replayTeamX, loggedTeamEagle, replayTeamEagle, rowFlips;
            public double seconds, forwardSec, backwardSec; // 노 젓기 전진 · 후진 시간(네 자리 합, 튜토리얼 지시 구간 빼고)
            public double[] offSec = new double[MoveRules.KindCount + 1];
            public List<ReqRec> requests = new();
            public List<InstrRec> rowInstr = new();
        }

        /// <summary>후보 기준 한 벌: 한 사람 동작 기준값 + (있으면) 다른 노 젓기 모델.</summary>
        sealed class Cand
        {
            public string name, modelPath, modelSha = "";
            public MoveThresholds th;
            public RowingModel model;
            public string Diff => th.Diff() + (modelPath == null ? "" : (th.Diff().Length > 0 ? "; " : "") + "model=" + Path.GetFileName(Path.GetDirectoryName(modelPath)) + "/" + Path.GetFileName(modelPath));
        }

        sealed class Game
        {
            public string Name, File, Date;
            public bool Cached;
            public Stats Base;
            public readonly List<Stats> Candidates = new();
        }

        // ---- 실행 ----

        [MenuItem("noddsay/Motion/Replay Camera Logs (Recognition Bench)")]
        public static void RunMenu()
        {
            var summary = Run(new Options { Open = true });
            Debug.Log(summary);
        }

        /// <summary>
        /// 배치 실행(밤 작업): Unity.exe -batchmode -quit -nographics -projectPath &lt;프로젝트&gt; -executeMethod Noddsay.Editor.CameraReplayBench.RunBatch
        ///   [-candidates &lt;파일&gt;] [-out &lt;폴더&gt;] [-logs &lt;폴더;폴더&gt;] [-fixed &lt;폴더;폴더&gt;] [-cache &lt;폴더&gt;] [-since yyyy-MM-dd] [-until yyyy-MM-dd] [-no-cache]
        /// 상대 경로는 프로젝트 폴더 기준. 성공하면 종료 코드 0, 실패하면 1.
        /// </summary>
        public static void RunBatch()
        {
            try
            {
                var o = ParseArgs(Environment.GetCommandLineArgs());
                Debug.Log("CameraReplayBench: " + Run(o));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("CameraReplayBench 배치 실패: " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>RunCommand 등 예전 호출용. root = 프로젝트 폴더(null이면 지금 프로젝트).</summary>
        public static string Run(string root = null, bool open = false) => Run(new Options { Root = root, Open = open });

        public static Options ParseArgs(string[] args)
        {
            var o = new Options();
            string Abs(string p) => Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(ProjectRoot(), p));
            for (var i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException(args[i] + " 뒤에 값이 없어요");
                switch (args[i])
                {
                    case "-candidates": o.CandidatesPath = Abs(Next()); break;
                    case "-out": o.OutDir = Abs(Next()); break;
                    case "-logs": o.LogDirs = Next().Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Abs).ToList(); break;
                    case "-fixed": o.FixedDirs = Next().Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Abs).ToList(); break;
                    case "-cache": o.CacheDir = Abs(Next()); break;
                    case "-since": o.Since = CheckDate(Next()); break;
                    case "-until": o.Until = CheckDate(Next()); break;
                    case "-no-cache": o.UseCache = false; break;
                }
            }
            return o;
        }

        static string CheckDate(string d) => Regex.IsMatch(d, @"^\d{4}-\d{2}-\d{2}$") ? d : throw new ArgumentException("날짜는 yyyy-MM-dd: " + d);
        static string ProjectRoot() => Directory.GetParent(Application.dataPath)!.FullName;

        public static string Run(Options o)
        {
            var watch = Stopwatch.StartNew();
            var root = o.Root ?? ProjectRoot();
            // The reporting tool keeps its data at the checkout root. A standalone Unity copy uses its own Logs.
            var checkout = Directory.GetParent(Path.GetFullPath(root));
            var reportRoot = checkout != null && Directory.Exists(Path.Combine(checkout.FullName, "ai", "reports"))
                ? checkout.FullName : root;
            var reports = Path.Combine(reportRoot, "Logs", "camera-report");
            var outDir = o.OutDir ?? reports;
            Directory.CreateDirectory(outDir);
            var candidatesPath = o.CandidatesPath ?? Path.Combine(outDir, "candidates.txt");
            if (!File.Exists(candidatesPath))
            {
                if (o.CandidatesPath != null) throw new FileNotFoundException("후보 파일이 없어요", candidatesPath);
                File.WriteAllText(candidatesPath, DefaultCandidates, new UTF8Encoding(false));
            }
            var candidates = ReadCandidates(candidatesPath, out var errors);
            var modelText = File.ReadAllText(Path.Combine(root, ModelPath));
            var model = RowingModel.FromJson(modelText);
            var judge = JudgeVersion(root, modelText);
            var cacheDir = o.CacheDir ?? Path.Combine(reports, "replay-cache");
            if (o.UseCache) Directory.CreateDirectory(cacheDir);
            var logDirs = o.LogDirs ?? new List<string> { reports, Path.Combine(root, "Logs", "camera") };

            var fixedDirs = o.FixedDirs ?? new List<string>();
            IEnumerable<string> LogsIn(string dir) => !Directory.Exists(dir) ? Enumerable.Empty<string>()
                : Directory.GetFiles(dir, "*.csv*", SearchOption.AllDirectories)
                    .Where(f => (f.EndsWith(".csv") || f.EndsWith(".csv.gz")) && new FileInfo(f).Length <= MaxLogBytes).Select(Path.GetFullPath);
            var fixedFiles = new HashSet<string>(fixedDirs.SelectMany(LogsIn), StringComparer.OrdinalIgnoreCase);
            var files = logDirs.SelectMany(LogsIn).Concat(fixedFiles).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            files.Sort(StringComparer.Ordinal);

            var hashes = new FileHashes(o.UseCache ? Path.Combine(cacheDir, "files.json") : null);
            var games = new List<Game>();
            int old = 0, outside = 0, replays = 0, cacheHits = 0;
            var rowingWindows = new List<WinRec>();
            double replaySec = 0;
            try
            {
                for (var i = 0; i < files.Count; i++)
                {
                    if (!Application.isBatchMode && EditorUtility.DisplayCancelableProgressBar("카메라 로그 재생", Path.GetFileName(files[i]), i / (float)files.Count)) break;
                    var date = PeekDate(files[i]);
                    if (!fixedFiles.Contains(files[i]) && ((o.Since != null && string.CompareOrdinal(date, o.Since) < 0) || (o.Until != null && string.CompareOrdinal(date, o.Until) > 0))) { outside++; continue; }
                    var logHash = hashes.Get(files[i]);
                    string text = null;
                    var allCached = true;
                    Stats Get(Cand cand)
                    {
                        var th = cand?.th;
                        var diff = th?.Diff() ?? "";
                        var modelSha = cand?.modelSha ?? "";
                        var key = diff + (modelSha.Length > 0 ? "|model=" + modelSha : "");
                        var path = Path.Combine(cacheDir, $"{logHash.Substring(0, 16)}-{judge}-{Sha(Encoding.UTF8.GetBytes(key)).Substring(0, 8)}.json");
                        if (o.UseCache && File.Exists(path))
                        {
                            try
                            {
                                var hit = JsonUtility.FromJson<Stats>(File.ReadAllText(path, Encoding.UTF8));
                                if (hit != null && hit.statsVersion == StatsVersion && hit.thresholds == diff && hit.model == modelSha) { cacheHits++; return hit; }
                            }
                            catch (Exception) { /* 깨진 캐시는 다시 계산 */ }
                        }
                        allCached = false;
                        text ??= ReadLog(files[i]) ?? "";
                        var t0 = watch.Elapsed.TotalSeconds;
                        var s = text.Contains(",P,") ? FromResult(CameraLogReplay.Run(text, cand?.model ?? model, th)) : new Stats { statsVersion = StatsVersion, thresholds = diff };
                        s.model = modelSha;
                        replaySec += watch.Elapsed.TotalSeconds - t0;
                        replays++;
                        if (o.UseCache) File.WriteAllText(path, JsonUtility.ToJson(s), new UTF8Encoding(false));
                        return s;
                    }
                    var b = Get(null);
                    if (!b.hasJoints) { old++; continue; }
                    var g = new Game { File = files[i], Date = date, Base = b };
                    g.Name = b.eventId.Length >= 8 ? b.eventId.Substring(0, 8) : Path.GetFileNameWithoutExtension(files[i]).Replace(".csv", "");
                    foreach (var cand in candidates) g.Candidates.Add(Get(cand));
                    g.Cached = allCached;
                    games.Add(g);
                    if (b.rowInstr.Count > 0)
                    {
                        text ??= ReadLog(files[i]) ?? "";
                        rowingWindows.AddRange(RowingWindows(text, model, g.Name, date));
                    }
                }
            }
            finally
            {
                if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
                hashes.Save();
            }

            var info = new RunInfo
            {
                Root = root, Judge = judge, Old = old, Outside = outside, Errors = errors, Replays = replays, CacheHits = cacheHits, ReplaySec = replaySec,
                Batch = Application.isBatchMode, Since = o.Since, Until = o.Until, CandidatesPath = candidatesPath, LogDirs = logDirs, FixedDirs = fixedDirs,
            };
            info.ElapsedSec = watch.Elapsed.TotalSeconds;
            var html = Path.Combine(outDir, "replay.html");
            File.WriteAllText(html, Html(games, candidates, info), new UTF8Encoding(false));
            var windowsPath = Path.Combine(outDir, "rowing-windows.json");
            if (rowingWindows.Count > 0) File.WriteAllText(windowsPath, WindowsJson(rowingWindows, judge), new UTF8Encoding(false));
            else if (File.Exists(windowsPath)) File.Delete(windowsPath);
            info.RowingWindows = rowingWindows.Count;
            var json = Path.Combine(outDir, "replay.json");
            info.ElapsedSec = watch.Elapsed.TotalSeconds;
            File.WriteAllText(json, Json(games, candidates, info), new UTF8Encoding(false));
            if (o.Open) Application.OpenURL("file:///" + html.Replace('\\', '/'));
            return Summary(games, candidates, info, html, json);
        }

        sealed class RunInfo
        {
            public string Root, Judge, Since, Until, CandidatesPath;
            public List<string> Errors, LogDirs, FixedDirs;
            public int Old, Outside, Replays, CacheHits, RowingWindows;
            public double ReplaySec, ElapsedSec;
            public bool Batch;
        }

        static Stats FromResult(CameraLogReplay.Result r)
        {
            var s = new Stats
            {
                statsVersion = StatsVersion, thresholds = r.Thresholds, hasJoints = r.HasJoints, eventId = r.EventId, version = r.ClientVersion, map = r.MapId,
                frames = r.Frames, compared = r.Compared, movesSame = r.MovesSame, rowSame = r.RowSame, trackSame = r.TrackSame,
                loggedTeamX = r.LoggedTeamX, replayTeamX = r.ReplayTeamX, loggedTeamEagle = r.LoggedTeamEagle, replayTeamEagle = r.ReplayTeamEagle,
                rowFlips = r.RowFlips, seconds = r.Seconds, forwardSec = r.RaceForwardSec, backwardSec = r.RaceBackwardSec, offSec = (double[])r.OffRequestOnSec.Clone(),
            };
            if (s.map == TutorialMap)
            {
                s.forwardSec = s.backwardSec = 0;
                s.rowFlips = 0;
                s.offSec = new double[s.offSec.Length];
            }
            foreach (var q in r.RowInstructions)
                s.rowInstr.Add(new InstrRec
                {
                    slot = q.Slot, dir = q.Dir.ToString(), end = q.End, atMs = q.AtMs, sec = q.Sec, correctSec = q.CorrectSec, oppositeSec = q.OppositeSec, noneSec = q.NoneSec, lostSec = q.LostSec,
                });
            foreach (var q in r.Requests)
            {
                var rec = new ReqRec { id = q.Id, slot = q.Slot, codes = q.Codes, counted = q.Counted, logged = q.LoggedMs != null, replay = q.ReplayMs != null, replayMs = q.ReplayMs ?? -1 };
                foreach (var (slot, n) in q.Near)
                    rec.near.Add(new NearRec
                    {
                        slot = slot, share = n.Share, known = n.Best.Known, cond = n.Best.Cond ?? "",
                        value = n.Best.Known ? n.Best.Value : 0, threshold = n.Best.Known ? n.Best.Threshold : 0, slack = n.Best.Known ? n.Best.Slack : 0, above = n.Best.Above,
                    });
                s.requests.Add(rec);
            }
            return s;
        }

        // 판정기 버전: 판정 코드(Scripts/Motion 아래 .cs) · 노 젓기 모델 · 이 벤치의 Stats 형식. 하나라도 바뀌면 캐시를 다시 만든다.
        static string JudgeVersion(string root, string modelText)
        {
            var sb = new StringBuilder("stats=").Append(StatsVersion).Append('\n');
            var dir = Path.Combine(root, JudgeDir);
            foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                sb.Append(f.Substring(dir.Length).Replace('\\', '/')).Append('\n').Append(File.ReadAllText(f).Replace("\r\n", "\n")).Append('\n');
            sb.Append(modelText.Replace("\r\n", "\n"));
            return Sha(Encoding.UTF8.GetBytes(sb.ToString())).Substring(0, 12);
        }

        static string Sha(byte[] data)
        {
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        // 로그 파일 해시(내용). 크기 · 수정 시각이 같으면 지난번 해시를 다시 쓴다(개발 기록은 수 GB라 매번 읽지 않게).
        sealed class FileHashes
        {
            [Serializable] public sealed class Entry { public string path; public long size, mtime; public string sha; }
            [Serializable] public sealed class Table { public List<Entry> files = new(); }
            readonly string m_Path;
            readonly Dictionary<string, Entry> m_Map = new();
            bool m_Dirty;

            public FileHashes(string path)
            {
                m_Path = path;
                if (path == null || !File.Exists(path)) return;
                try { foreach (var e in JsonUtility.FromJson<Table>(File.ReadAllText(path)).files) m_Map[e.path] = e; }
                catch (Exception) { /* 다시 만듦 */ }
            }

            public string Get(string file)
            {
                var fi = new FileInfo(file);
                long size = fi.Length, mtime = fi.LastWriteTimeUtc.Ticks;
                if (m_Map.TryGetValue(file, out var e) && e.size == size && e.mtime == mtime) return e.sha;
                var sha = Sha(File.ReadAllBytes(file));
                m_Map[file] = new Entry { path = file, size = size, mtime = mtime, sha = sha };
                m_Dirty = true;
                return sha;
            }

            public void Save()
            {
                if (m_Path == null || !m_Dirty) return;
                var t = new Table();
                t.files.AddRange(m_Map.Values.OrderBy(e => e.path, StringComparer.Ordinal));
                File.WriteAllText(m_Path, JsonUtility.ToJson(t), new UTF8Encoding(false));
            }
        }

        // 경기 날짜(yyyy-MM-dd): #meta startedAt → 파일 이름(camera-20261111-125804) → 파일 수정 날짜
        static readonly Regex k_Started = new("\"startedAt\"\\s*:\\s*\"(\\d{4}-\\d{2}-\\d{2})");
        static readonly Regex k_FileDate = new(@"(20\d{2})(\d{2})(\d{2})-\d{6}");

        static string PeekDate(string path)
        {
            try
            {
                using Stream raw = File.OpenRead(path);
                using var stream = path.EndsWith(".gz") ? new GZipStream(raw, CompressionMode.Decompress) : raw;
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var buf = new char[8192];
                var n = reader.ReadBlock(buf, 0, buf.Length);
                var m = k_Started.Match(new string(buf, 0, n));
                if (m.Success) return m.Groups[1].Value;
            }
            catch (Exception) { /* 아래로 */ }
            var f = k_FileDate.Match(Path.GetFileName(path));
            if (f.Success) return $"{f.Groups[1].Value}-{f.Groups[2].Value}-{f.Groups[3].Value}";
            return File.GetLastWriteTime(path).ToString("yyyy-MM-dd", Inv);
        }

        static string ReadLog(string path)
        {
            try
            {
                if (!path.EndsWith(".gz")) return File.ReadAllText(path, Encoding.UTF8);
                using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
                using var reader = new StreamReader(gz, Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch (Exception e)
            {
                Debug.LogWarning("CameraReplayBench: 못 읽음 " + path + " " + e.Message);
                return null;
            }
        }

        // 한 줄에 하나: "이름: 기준=값; 기준=값" 또는 "이름: model=노 젓기 모델 경로"(둘 다 써도 됨). 모델 경로는 절대 경로 또는 후보 파일 기준.
        static List<Cand> ReadCandidates(string path, out List<string> errors)
        {
            var list = new List<Cand>();
            errors = new List<string>();
            var models = new Dictionary<string, (RowingModel model, string sha)>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var colon = line.IndexOf(':');
                var name = colon > 0 ? line.Substring(0, colon).Trim() : line;
                var parts = (colon > 0 ? line.Substring(colon + 1) : line).Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                string modelPath = null;
                var modelPart = parts.FirstOrDefault(x => x.StartsWith("model=", StringComparison.Ordinal));
                if (modelPart != null)
                {
                    parts.Remove(modelPart);
                    modelPath = modelPart.Substring(6).Trim();
                    if (!Path.IsPathRooted(modelPath)) modelPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, modelPath));
                }
                var th = MoveThresholds.Parse(string.Join(";", parts), out var err);
                if (th == null) { errors.Add(name + " — " + err); continue; }
                var cand = new Cand { name = name, th = th, modelPath = modelPath };
                if (modelPath != null)
                {
                    try
                    {
                        if (!models.TryGetValue(modelPath, out var m))
                        {
                            var text = File.ReadAllText(modelPath);
                            m = (RowingModel.FromJson(text), Sha(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"))).Substring(0, 12));
                            models[modelPath] = m;
                        }
                        (cand.model, cand.modelSha) = m;
                    }
                    catch (Exception e) { errors.Add(name + " — 노 젓기 모델을 못 읽었어요: " + modelPath + " " + e.Message); continue; }
                }
                list.Add(cand);
            }
            return list;
        }

        // ---- 집계 ----

        static readonly Dictionary<string, string> MotionKo = new()
        {
            ["EscapeX"] = "탈출 X", ["CrocClap"] = "악어박수", ["DodgeLeft"] = "왼쪽 피하기", ["DodgeRight"] = "오른쪽 피하기", ["Bow"] = "숙이기", ["CircleO"] = "O",
            ["Eagle"] = "독수리", ["Peek"] = "눈 가리기", ["Hula"] = "울라울라", ["Surprise"] = "상상도 못한 정체", ["Patmat"] = "패트와매트", ["Fusion"] = "퓨전", ["Tada"] = "짜란",
        };

        // json 키: 동작 코드(퀴즈면 A|B) + ":solo"(한 사람) / ":team"(팀)
        static string MotionId(ReqRec q) => q.codes + (q.slot > 0 ? ":solo" : ":team");

        static string MotionLabel(ReqRec q)
        {
            var parts = q.codes.Split('|').Select(c => MotionKo.TryGetValue(c, out var ko) ? ko : c).ToArray();
            return string.Join(" / ", parts) + (parts.Length > 1 ? " (퀴즈)" : "") + (q.slot > 0 ? " · 한 사람" : " · 팀");
        }

        // 성공률: 게임이 일찍 거둔 요청(취소)은 빼되, 다시 돌린 판정기가 취소 전에 잡았으면 성공으로 센다
        static (int hit, int n) Success(IEnumerable<ReqRec> qs, bool replay)
        {
            int hit = 0, n = 0;
            foreach (var q in qs)
            {
                var ok = replay ? q.replay : q.logged;
                if (!ok && !q.counted) continue;
                n++;
                if (ok) hit++;
            }
            return (hit, n);
        }

        static (int gained, int lost) Versus(IEnumerable<Game> games, Func<Game, Stats> pick)
        {
            int gained = 0, lost = 0;
            foreach (var g in games)
            {
                var a = pick(g).requests;
                var b = g.Base.requests;
                for (var i = 0; i < a.Count && i < b.Count; i++)
                {
                    if (a[i].replay && !b[i].replay) gained++;
                    if (!a[i].replay && b[i].replay) lost++;
                }
            }
            return (gained, lost);
        }

        static string Summary(List<Game> games, List<Cand> candidates, RunInfo info, string html, string json)
        {
            var sb = new StringBuilder();
            int compared = games.Sum(g => g.Base.compared), same = games.Sum(g => g.Base.movesSame);
            sb.Append($"카메라 로그 재생: {games.Count}판(관절 없는 예전 로그 {info.Old}개, 날짜 밖 {info.Outside}개 건너뜀), 동작 판정 일치 {Pct(same, compared)} ({same}/{compared})");
            var (h, n) = Success(games.SelectMany(g => g.Base.requests), true);
            sb.Append($", 요청 성공 {h}/{n}");
            for (var i = 0; i < candidates.Count; i++)
            {
                var (ch, cn) = Success(games.SelectMany(g => g.Candidates[i].requests), true);
                sb.Append($"\n  후보 {candidates[i].name}: 요청 성공 {ch}/{cn}");
            }
            sb.Append($"\n재생 {info.Replays}번({info.ReplaySec:0.0}초) · 캐시 {info.CacheHits}번 · 전체 {info.ElapsedSec:0.0}초 · 판정기 {info.Judge}");
            sb.Append("\n→ ").Append(html).Append("\n→ ").Append(json);
            return sb.ToString();
        }

        // ---- JSON(ai/motion-improve가 읽음) ----

        sealed class JObj : List<KeyValuePair<string, object>>
        {
            public void Add(string key, object value) => Add(new KeyValuePair<string, object>(key, value));
        }

        static void WriteJson(StringBuilder sb, object v, int depth)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s: WriteString(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int i: sb.Append(i.ToString(Inv)); break;
                case long l: sb.Append(l.ToString(Inv)); break;
                case double d: sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : Math.Round(d, 6).ToString("R", Inv)); break;
                case JObj o:
                    sb.Append('{');
                    for (var k = 0; k < o.Count; k++)
                    {
                        if (k > 0) sb.Append(',');
                        if (depth < 2) sb.Append('\n').Append(' ', (depth + 1) * 2);
                        WriteString(sb, o[k].Key);
                        sb.Append(':');
                        WriteJson(sb, o[k].Value, depth + 1);
                    }
                    if (depth < 2 && o.Count > 0) sb.Append('\n').Append(' ', depth * 2);
                    sb.Append('}');
                    break;
                case System.Collections.IEnumerable list:
                    sb.Append('[');
                    var first = true;
                    foreach (var item in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        if (depth < 2) sb.Append('\n').Append(' ', (depth + 1) * 2);
                        WriteJson(sb, item, depth + 1);
                    }
                    if (depth < 2 && !first) sb.Append('\n').Append(' ', depth * 2);
                    sb.Append(']');
                    break;
                default: WriteString(sb, Convert.ToString(v, Inv)); break;
            }
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < ' ') sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }

        static readonly string[] OffNames = Enumerable.Range(0, MoveRules.KindCount).Select(k => ((MoveKind)k).ToString()).Append("EscapeX").ToArray();

        // 경기 묶음 하나(전체 · 날짜 하나)의 한 기준 결과
        static JObj Block(List<Game> games, Func<Game, Stats> pick)
        {
            var stats = games.Select(pick).ToList();
            var reqs = stats.SelectMany(s => s.requests).ToList();
            var (h, n) = Success(reqs, true);
            var off = new JObj();
            for (var k = 0; k < OffNames.Length; k++) off.Add(OffNames[k], stats.Sum(s => k < s.offSec.Length ? s.offSec[k] : 0));
            var motions = reqs.GroupBy(MotionId).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x =>
            {
                var (mh, mn) = Success(x, true);
                var (lh, ln) = Success(x, false);
                var q = x.First();
                return (object)new JObj
                {
                    { "id", x.Key }, { "codes", q.codes }, { "solo", q.slot > 0 }, { "label", MotionLabel(q) },
                    { "hit", mh }, { "n", mn }, { "loggedHit", lh }, { "loggedN", ln },
                };
            }).ToList();
            return new JObj
            {
                { "games", games.Count }, { "minutes", stats.Where(s => s.map != TutorialMap).Sum(s => s.seconds) / 60 },
                { "hit", h }, { "n", n }, { "motions", motions }, { "offSec", off }, { "offSecTotal", stats.Sum(s => s.offSec.Sum()) },
                { "forwardSec", stats.Sum(s => s.forwardSec) }, { "backwardSec", stats.Sum(s => s.backwardSec) }, { "rowFlips", stats.Sum(s => s.rowFlips) },
                { "teamX", stats.Sum(s => s.replayTeamX) }, { "teamEagle", stats.Sum(s => s.replayTeamEagle) },
                { "tutorial", Tutorial(stats.SelectMany(s => s.rowInstr)) },
            };
        }

        // 튜토리얼 노 젓기 지시 채점(건너뜀 · 화면 나감 · 다음 지시로 바뀐 것은 뺌). 정답률 = 맞음 ÷ (채점 시간 - 못 봄)
        static readonly HashSet<string> SkipEnds = new() { "skip", "cancel", "replaced" };

        static JObj Tutorial(IEnumerable<InstrRec> all)
        {
            var list = all.ToList();
            JObj Dir(string dir)
            {
                var q = list.Where(x => x.dir == dir && !SkipEnds.Contains(x.end ?? "")).ToList();
                return new JObj
                {
                    { "n", q.Count }, { "sec", q.Sum(x => x.sec) }, { "correctSec", q.Sum(x => x.correctSec) }, { "oppositeSec", q.Sum(x => x.oppositeSec) },
                    { "noneSec", q.Sum(x => x.noneSec) }, { "lostSec", q.Sum(x => x.lostSec) },
                };
            }
            return new JObj { { "Forward", Dir("Forward") }, { "Backward", Dir("Backward") }, { "skipped", list.Count(x => SkipEnds.Contains(x.end ?? "")) } };
        }

        static (double correct, double opposite) TutorialRate(IEnumerable<InstrRec> all, string dir)
        {
            var q = all.Where(x => x.dir == dir && !SkipEnds.Contains(x.end ?? "")).ToList();
            var seen = q.Sum(x => x.sec - x.lostSec);
            return seen > 0 ? (q.Sum(x => x.correctSec) / seen, q.Sum(x => x.oppositeSec) / seen) : (double.NaN, double.NaN);
        }

        // ---- 학습용 노 젓기 창(튜토리얼 지시 구간) ----

        [Serializable] public sealed class WinRec { public string game, date, dir, end; public int slot; public double t, sdy, pFwd, pBack, pNone; public double[] x; }
        public const double TrainSettleMs = 500; // 학습 창(1.2초)은 지시 + 0.5초 뒤에 시작하는 것부터 — 사람이 따라 하기 전 장면은 넣지 않는다

        // 게임 RowingLive와 같은 창(장면마다 자리별 특징, 0.1초마다 최근 1.2초, 장면 수는 RowingFeatures.Enough)을 같은 RowingFeatures로 계산해, 지시 구간 안의 것만 라벨(fwd · back)과 함께 낸다.
        // p* = 지금 모델 확률(직전 창과 섞지 않은 값), 라벨 정리(지금 모델과 크게 반대)에 쓴다.
        static List<WinRec> RowingWindows(string text, RowingModel model, string game, string date)
        {
            var result = new List<WinRec>();
            var lines = text.Split('\n');
            var instr = new List<(int slot, string dir, double at, double until, string end)>();
            foreach (var raw in lines)
            {
                var c = raw.TrimEnd('\r').Split(',');
                if (c.Length < 5 || !double.TryParse(c[0], NumberStyles.Float, Inv, out var t)) continue;
                var ms = t * 1000;
                if (c[1] == "RREQ" && int.TryParse(c[2], out var slot) && (c[3] == "Forward" || c[3] == "Backward") && double.TryParse(c[4], NumberStyles.Float, Inv, out var win))
                {
                    var k = instr.FindLastIndex(q => q.slot == slot);
                    if (k >= 0 && instr[k].end == "" && ms <= instr[k].until) instr[k] = (instr[k].slot, instr[k].dir, instr[k].at, ms, "replaced");
                    instr.Add((slot, c[3], ms, ms + win, ""));
                }
                else if (c[1] == "RREQEND" && int.TryParse(c[2], out var es))
                {
                    var k = instr.FindLastIndex(q => q.slot == es);
                    if (k >= 0 && instr[k].end == "" && instr[k].dir == c[3]) instr[k] = (es, instr[k].dir, instr[k].at, Math.Min(ms, instr[k].until), c[4]);
                }
            }
            var usable = instr.Where(q => !SkipEnds.Contains(q.end)).ToList();
            if (usable.Count == 0) return result;

            var frames = new List<RowFrame>[5];
            var poses = new SeatPose[5];
            var present = new bool[5];
            var lastPred = new double[5];
            for (var i = 0; i < 5; i++) { frames[i] = new List<RowFrame>(); poses[i] = new SeatPose(); lastPred[i] = -1e9; }
            var inFrame = false;
            double frameMs = 0;
            void Finish()
            {
                if (!inFrame) return;
                inFrame = false;
                for (var slot = 1; slot <= 4; slot++)
                {
                    if (present[slot])
                    {
                        var f = RowingFeatures.Frame(frameMs, poses[slot].landmarks, poses[slot].world);
                        if (f != null) frames[slot].Add(f);
                    }
                    frames[slot].RemoveAll(q => q.t < frameMs - 2500);
                    if (frameMs - lastPred[slot] < 100) continue;
                    lastPred[slot] = frameMs;
                    var hit = usable.FindLast(q => q.slot == slot && frameMs >= q.at + TrainSettleMs + 1200 && frameMs <= q.until);
                    if (hit.dir == null) continue;
                    var x = RowingFeatures.Window(frames[slot].FindAll(q => q.t > frameMs - 1200));
                    if (x == null) continue;
                    var p = model.Probs(x);
                    result.Add(new WinRec
                    {
                        game = game, date = date, slot = slot, dir = hit.dir == "Forward" ? "fwd" : "back", end = hit.end, t = frameMs / 1000, x = x,
                        sdy = x[RowingFeatures.SDY], pFwd = p[model.FwdIndex], pBack = p[model.BackIndex], pNone = p[model.NoneIndex],
                    });
                }
            }
            foreach (var raw in lines)
            {
                var c = raw.TrimEnd('\r').Split(',');
                if (c.Length < 2 || !double.TryParse(c[0], NumberStyles.Float, Inv, out var t)) continue;
                if (c[1] == "J")
                {
                    if (inFrame && c.Length > 2 && int.TryParse(c[2], out var js) && js >= 1 && js <= 4 && CameraLogFormat.ParseJoints(c, 3, poses[js])) present[js] = true;
                    continue;
                }
                Finish();
                if (c[1] != "P") continue;
                inFrame = true;
                frameMs = t * 1000 - (c.Length > 3 && double.TryParse(c[3], NumberStyles.Float, Inv, out var lag) ? lag : 0);
                Array.Clear(present, 0, present.Length);
            }
            Finish();
            return result;
        }

        static string WindowsJson(List<WinRec> windows, string judge)
        {
            var root = new JObj
            {
                { "schema", 1 }, { "judgeVersion", judge }, { "featureCount", RowingFeatures.Count }, { "trainSettleMs", TrainSettleMs },
                { "windows", windows.Select(w => (object)new JObj
                    {
                        { "game", w.game }, { "date", w.date }, { "slot", w.slot }, { "dir", w.dir }, { "end", w.end }, { "t", w.t },
                        { "sdy", w.sdy }, { "pFwd", w.pFwd }, { "pBack", w.pBack }, { "pNone", w.pNone }, { "x", w.x },
                    }).ToList() },
            };
            var sb = new StringBuilder();
            WriteJson(sb, root, 0);
            return sb.Append('\n').ToString();
        }

        static string Json(List<Game> games, List<Cand> candidates, RunInfo info)
        {
            var dates = games.Select(g => g.Date).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
            JObj Entry(string name, MoveThresholds th, bool isBase, Func<Game, Stats> pick, Cand cand = null)
            {
                var changes = new JObj();
                if (th != null)
                    foreach (var key in MoveThresholds.Names)
                        if (th.TryGet(key, out var v) && MoveThresholds.Default.TryGet(key, out var d) && v != d) changes.Add(key, v);
                var (gained, lost) = isBase ? (0, 0) : Versus(games, pick);
                return new JObj
                {
                    { "name", name }, { "isBase", isBase }, { "diff", cand?.Diff ?? th?.Diff() ?? "" }, { "changes", changes }, { "gained", gained }, { "lost", lost },
                    { "model", cand?.modelPath }, { "modelSha", cand?.modelSha ?? "" },
                    { "total", Block(games, pick) },
                    { "byDate", dates.Select(d => { var b = Block(games.Where(g => g.Date == d).ToList(), pick); b.Insert(0, new KeyValuePair<string, object>("date", d)); return (object)b; }).ToList() },
                };
            }

            var list = new List<object> { Entry("지금 기준", null, true, g => g.Base) };
            for (var i = 0; i < candidates.Count; i++)
            {
                var idx = i;
                list.Add(Entry(candidates[i].name, candidates[i].th, false, g => g.Candidates[idx], candidates[i]));
            }

            var current = new JObj();
            foreach (var key in MoveThresholds.Names)
                if (MoveThresholds.Default.TryGet(key, out var v)) current.Add(key, v);

            var near = new List<object>();
            foreach (var g in games)
                foreach (var q in g.Base.requests)
                {
                    if (q.replay || !q.counted) continue;
                    foreach (var s in q.near)
                        near.Add(new JObj
                        {
                            { "game", g.Name }, { "date", g.Date }, { "request", q.id }, { "motion", MotionId(q) }, { "codes", q.codes }, { "slot", s.slot }, { "share", s.share },
                            { "cond", s.known ? s.cond : null }, { "value", s.value }, { "threshold", s.threshold }, { "above", s.above }, { "slack", s.slack },
                        });
                }

            var root = new JObj
            {
                { "schema", JsonSchema }, { "createdAt", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ssK", Inv) }, { "judgeVersion", info.Judge }, { "statsVersion", StatsVersion },
                { "batch", info.Batch }, { "since", info.Since }, { "until", info.Until }, { "candidatesFile", info.CandidatesPath }, { "logDirs", info.LogDirs }, { "fixedDirs", info.FixedDirs },
                { "timing", new JObj { { "elapsedSec", info.ElapsedSec }, { "replays", info.Replays }, { "replaySec", info.ReplaySec }, { "cacheHits", info.CacheHits } } },
                { "skipped", new JObj { { "noJoints", info.Old }, { "outsideDates", info.Outside } } },
                { "rowingWindows", info.RowingWindows },
                { "errors", info.Errors },
                { "dates", dates },
                { "thresholds", current },
                { "games", games.Select(g => (object)new JObj
                    {
                        { "name", g.Name }, { "file", g.File }, { "date", g.Date }, { "eventId", g.Base.eventId }, { "version", g.Base.version }, { "map", g.Base.map },
                        { "minutes", g.Base.seconds / 60 }, { "compared", g.Base.compared }, { "movesSame", g.Base.movesSame }, { "rowSame", g.Base.rowSame },
                        { "trackSame", g.Base.trackSame }, { "requests", g.Base.requests.Count }, { "cached", g.Cached },
                    }).ToList() },
                { "candidates", list },
                { "nearMisses", near },
            };
            var sb = new StringBuilder();
            WriteJson(sb, root, 0);
            return sb.Append('\n').ToString();
        }

        // ---- HTML ----

        static string E(object v) => WebUtility.HtmlEncode(Convert.ToString(v, Inv) ?? "");
        static string Pct(int a, int b) => b == 0 ? "–" : (a * 100.0 / b).ToString("0.0", Inv) + "%";
        static string Rate(int a, int b) => b == 0 ? "–" : $"{(a * 100.0 / b).ToString("0", Inv)}% <span class=dim>({a}/{b})</span>";
        static string F1(double v) => v.ToString("0.0", Inv);

        static readonly Dictionary<string, string> CondKo = new()
        {
            ["OAbove"] = "O: 손목이 코보다 위", ["OStill"] = "O: 손 멈춤",
            ["EagleSpread"] = "독수리: 두 손목 사이(어깨너비)", ["EagleLow"] = "독수리: 손 높이(어깨선 아래)", ["EagleStill"] = "독수리: 손 멈춤",
            ["PeekX"] = "눈 가리기: 손이 가운데", ["PeekLow"] = "눈 가리기: 손 높이", ["PeekAbove"] = "눈 가리기: 손이 코 근처", ["PeekSpread"] = "눈 가리기: 두 손 좌우", ["PeekStill"] = "눈 가리기: 손 멈춤",
            ["Lean"] = "피하기: 몸 기울기", ["BowTorso"] = "몸통/어깨 비율", ["BowNose"] = "숙이기: 코 높이",
            ["UpHigh"] = "정체: 위 손 높이", ["UpOut"] = "정체: 위 손 바깥", ["DownLow0"] = "정체: 아래 손 높이(위쪽 한계)", ["DownLow1"] = "정체: 아래 손 높이(아래쪽 한계)",
            ["DownOut"] = "정체: 아래 손 바깥", ["UpSide"] = "정체: 두 손 반대쪽", ["UpStill"] = "정체: 손 멈춤",
            ["CrocGap"] = "악어박수: 입 벌림", ["CrocDx"] = "악어박수: 두 손 좌우 차이", ["CrocHigh"] = "악어박수: 위 손 높이", ["CrocLow0"] = "악어박수: 아래 손 높이(위)", ["CrocLow1"] = "악어박수: 아래 손 높이(아래)",
            ["EscapeWristUp"] = "탈출 X: 손목이 팔꿈치 위", ["EscapeCross"] = "탈출 X: 손목 엇갈림", ["EscapeEye"] = "탈출 X: 검지가 눈에서 떨어짐", ["EscapeGather"] = "탈출 X: 손이 가운데", ["EscapeGap"] = "탈출 X: 두 손 사이",
        };

        static string Html(List<Game> games, List<Cand> candidates, RunInfo info)
        {
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=ko><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>카메라 로그 재생 벤치</title><style>")
              .Append(":root{--bg:#f7f7f5;--card:#fff;--ink:#1d1d1b;--soft:#6b6b66;--line:#e3e2dc;--good:#2f7d4f;--bad:#c0392b}")
              .Append("@media (prefers-color-scheme:dark){:root{--bg:#161615;--card:#1f1f1d;--ink:#ecebe6;--soft:#a3a29c;--line:#34332f;--good:#5cbf86;--bad:#ef6f61}}")
              .Append("body{margin:0;background:var(--bg);color:var(--ink);font:14px/1.55 -apple-system,'Segoe UI','Malgun Gothic',sans-serif}main{max-width:1100px;margin:0 auto;padding:24px 16px 64px}")
              .Append("h1{font-size:22px;margin:0 0 4px}h2{font-size:17px;margin:32px 0 8px}.note{color:var(--soft);margin:4px 0 10px}.wrap{overflow-x:auto;background:var(--card);border:1px solid var(--line);border-radius:10px}")
              .Append("table{border-collapse:collapse;width:100%;min-width:560px}th,td{padding:7px 10px;border-bottom:1px solid var(--line);text-align:right;white-space:nowrap}th{color:var(--soft);font-size:12px;font-weight:600}")
              .Append("td:first-child,th:first-child{text-align:left}tr:last-child td{border-bottom:0}.dim{color:var(--soft)}.up{color:var(--good)}.down{color:var(--bad)}code{font-size:12px}</style></head><body><main>")
              .Append("<h1>카메라 로그 재생 벤치</h1><p class=note>경기 로그의 관절을 실제 판정기에 다시 넣어 봤어요. 게임 반응(다음 요청 등)은 로그 그대로라, 기준을 바꿨을 때 게임 흐름까지 바뀌지는 않아요. ")
              .Append($"다시 돌린 경기 {games.Count}판, 관절이 없는 예전 로그 {info.Old}개{(info.Outside > 0 ? $" · 날짜 밖 {info.Outside}개" : "")}는 건너뛰었어요.</p>")
              .Append($"<p class=note>판정기 버전 <code>{E(info.Judge)}</code> · 재생 {info.Replays}번 · 캐시 {info.CacheHits}번 · 전체 {F1(info.ElapsedSec)}초{(info.Batch ? " · 배치 실행" : "")}</p>");
            foreach (var e in info.Errors) sb.Append("<p class=down>후보를 못 읽었어요: ").Append(E(e)).Append("</p>");

            // 1. 일치율
            sb.Append("<h2>1. 지금 기준으로 다시 돌린 결과가 게임과 같은가</h2><p class=note>첫 3초는 빼고, 자리마다 장면마다 켜진 동작 · 노 젓기 · 잡힘을 비교해요. 관절을 로그 정밀도로 줄여 남겨서 기준 바로 근처 장면은 드물게 달라질 수 있어요.</p>");
            var rows = new StringBuilder();
            foreach (var g in games)
            {
                var b = g.Base;
                int reqSame = b.requests.Count(q => q.logged == q.replay);
                rows.Append($"<tr><td><code>{E(g.Name)}</code></td><td>{E(g.Date)}</td><td>{E(b.version)}</td><td>{E(b.map)}</td><td>{F1(b.seconds / 60)}분</td><td>{b.compared}</td>")
                    .Append($"<td>{Pct(b.movesSame, b.compared)}</td><td>{Pct(b.rowSame, b.compared)}</td><td>{Pct(b.trackSame, b.compared)}</td><td>{reqSame}/{b.requests.Count}</td>")
                    .Append($"<td>{b.loggedTeamX} / {b.replayTeamX}</td><td>{b.loggedTeamEagle} / {b.replayTeamEagle}</td></tr>");
            }
            Table(sb, new[] { "경기", "날짜", "버전", "맵", "길이", "비교한 자리·장면", "켜진 동작 같음", "노 젓기 같음", "잡힘 같음", "요청 결과 같음", "팀 X 로그/재생", "팀 독수리 로그/재생" }, rows);

            // 2. 근접 점수
            sb.Append("<h2>2. 놓친 요청은 동작에 얼마나 가까웠나 (지금 기준)</h2><p class=note>요청 동안 그 동작 장면 비율이 가장 높았던 값(30% 넘으면 켜짐)과, 가장 가까웠던 장면에서 가장 모자란 조건이에요. ")
              .Append("여유가 0에 가까운 실패가 많으면 그 기준을 조금 바꿔 볼 만하고, 많이 모자라면 사람이 안 했거나 안내 문제일 가능성이 커요.</p>");
            rows.Clear();
            foreach (var grp in games.SelectMany(g => g.Base.requests).Where(q => !q.replay && q.counted).GroupBy(MotionLabel).OrderByDescending(x => x.Count()))
            {
                var seats = grp.SelectMany(q => q.near).ToList();
                var tried = seats.Count(s => s.share > 0);
                var conds = seats.Where(s => s.known).GroupBy(s => s.cond).OrderByDescending(x => x.Count()).Take(3)
                    .Select(c =>
                    {
                        var vals = c.Select(s => s.value).OrderBy(v => v).ToList();
                        var med = vals[vals.Count / 2];
                        var first = c.First();
                        var name = CondKo.TryGetValue(c.Key, out var ko) ? ko : c.Key;
                        return $"{E(name)} {c.Count()}번 <span class=dim>(가운데 값 {med.ToString("0.00", Inv)}, 기준 {(first.above ? "&gt;" : "&lt;")} {first.threshold.ToString("0.##", Inv)})</span>";
                    });
                rows.Append($"<tr><td>{E(grp.Key)}</td><td>{grp.Count()}</td><td>{seats.Count}</td><td>{tried}</td><td style='text-align:left'>{string.Join("<br>", conds)}</td></tr>");
            }
            if (rows.Length == 0) sb.Append("<p class=note>다시 돌린 경기에서 놓친 요청이 없어요.</p>");
            else Table(sb, new[] { "동작 · 대상", "놓친 요청", "대상 자리", "잠깐이라도 그 동작이 잡힘", "가장 많이 모자란 조건" }, rows);

            // 3. 후보 기준
            sb.Append("<h2>3. 기준을 바꾸면</h2><p class=note>후보는 <code>").Append(E(Path.GetFileName(info.CandidatesPath))).Append("</code>에 적어요(예: <code>독수리 덜 벌려도: EagleSpread=1.5</code>). ")
              .Append("'요청 없을 때 켜짐'은 요청이 걸리지 않은 자리에서 그 동작이 켜져 있던 시간(분당 초)으로, 늘면 잘못 잡을 위험 · 노 젓기가 멈출 위험이 커요(동작이 켜져 있으면 그 자리는 젓기를 안 봐요). ")
              .Append($"'노 젓기 뒤집힘'은 앞 ↔ 뒤가 {CameraLogReplay.FlipMs / 1000:0.#}초 안에 바뀐 횟수예요.</p>");
            var minutes = games.Where(g => g.Base.map != TutorialMap).Sum(g => g.Base.seconds) / 60;
            rows.Clear();
            void Line(string name, string diff, Func<Game, Stats> pick, bool isBase)
            {
                var (h, n) = Success(games.SelectMany(g => pick(g).requests), true);
                var (gained, lost) = isBase ? (0, 0) : Versus(games, pick);
                var off = new double[OffNames.Length];
                foreach (var g in games) for (var k = 0; k < off.Length && k < pick(g).offSec.Length; k++) off[k] += pick(g).offSec[k];
                var offText = string.Join(" · ", Enumerable.Range(0, off.Length).Where(k => off[k] > 0.05).OrderByDescending(k => off[k])
                    .Select(k => $"{OffNames[k]} {(minutes > 0 ? off[k] / minutes : 0).ToString("0.0", Inv)}"));
                rows.Append($"<tr><td>{E(name)}<br><code class=dim>{E(diff)}</code></td><td>{Rate(h, n)}</td><td><span class=up>+{gained}</span> / <span class=down>-{lost}</span></td>")
                    .Append($"<td style='text-align:left'>{(offText.Length > 0 ? offText : "–")}</td><td>{F1(games.Sum(g => pick(g).forwardSec))}초</td><td>{F1(games.Sum(g => pick(g).backwardSec))}초</td>")
                    .Append($"<td>{games.Sum(g => pick(g).rowFlips)}</td><td>{games.Sum(g => pick(g).replayTeamX)}</td><td>{games.Sum(g => pick(g).replayTeamEagle)}</td></tr>");
            }
            Line("지금 기준", "", g => g.Base, true);
            for (var i = 0; i < candidates.Count; i++)
            {
                var idx = i;
                Line(candidates[i].name, candidates[i].Diff, g => g.Candidates[idx], false);
            }
            Table(sb, new[] { "기준", "요청 성공률", "지금보다 잡음 / 놓침", "요청 없을 때 켜짐(분당 초)", "노 젓기 전진 합", "후진 합", "노 젓기 뒤집힘", "팀 X", "팀 독수리" }, rows);

            // 튜토리얼 노 젓기 지시
            if (games.Any(g => g.Base.rowInstr.Count > 0))
            {
                sb.Append("<h2>4. 튜토리얼 노 젓기 지시</h2><p class=note>지시(RREQ)마다 지시 ").Append(F1(CameraLogReplay.InstructionSettleMs / 1000))
                  .Append("초 뒤부터 끝까지, 판정기가 지시한 방향이었던 시간 비율이에요(카메라가 못 본 시간은 뺌). 경기 노 젓기 숫자(위 표)는 지시 구간을 빼고 셌어요. ")
                  .Append($"학습용 창 {info.RowingWindows}개를 <code>rowing-windows.json</code>에 뽑았어요.</p>");
                rows.Clear();
                string Cell((double correct, double opposite) v) => double.IsNaN(v.correct) ? "–" : $"{(v.correct * 100).ToString("0", Inv)}% <span class=dim>(반대 {(v.opposite * 100).ToString("0", Inv)}%)</span>";
                void TutLine(string name, Func<Game, Stats> pick)
                {
                    var all = games.SelectMany(g => pick(g).rowInstr).ToList();
                    rows.Append($"<tr><td>{E(name)}</td><td>{all.Count(x => x.dir == "Forward" && !SkipEnds.Contains(x.end ?? ""))}</td><td>{Cell(TutorialRate(all, "Forward"))}</td>")
                        .Append($"<td>{all.Count(x => x.dir == "Backward" && !SkipEnds.Contains(x.end ?? ""))}</td><td>{Cell(TutorialRate(all, "Backward"))}</td><td>{all.Count(x => SkipEnds.Contains(x.end ?? ""))}</td></tr>");
                }
                TutLine("지금 기준", g => g.Base);
                for (var i = 0; i < candidates.Count; i++)
                {
                    var idx = i;
                    TutLine(candidates[i].name, g => g.Candidates[idx]);
                }
                Table(sb, new[] { "기준", "앞으로 지시", "앞으로 맞음", "뒤로 지시", "뒤로 맞음", "건너뜀 · 바뀜" }, rows);
            }

            // 동작별
            var keys = games.SelectMany(g => g.Base.requests).Select(MotionLabel).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (keys.Count > 0)
            {
                rows.Clear();
                foreach (var key in keys)
                {
                    var mine = games.SelectMany(g => g.Base.requests).Where(q => MotionLabel(q) == key).ToList();
                    var (lh, ln) = Success(mine, false);
                    var (bh, bn) = Success(mine, true);
                    rows.Append($"<tr><td>{E(key)}</td><td>{Rate(lh, ln)}</td><td>{Rate(bh, bn)}</td>");
                    for (var i = 0; i < candidates.Count; i++)
                    {
                        var idx = i;
                        var (ch, cn) = Success(games.SelectMany(g => g.Candidates[idx].requests).Where(q => MotionLabel(q) == key), true);
                        rows.Append($"<td>{Rate(ch, cn)}</td>");
                    }
                    rows.Append("</tr>");
                }
                Table(sb, new[] { "동작 · 대상", "게임(로그)", "지금 기준 재생" }.Concat(candidates.Select(c => c.name)).ToArray(), rows);
            }
            sb.Append("</main></body></html>");
            return sb.ToString();
        }

        static void Table(StringBuilder sb, string[] head, StringBuilder rows)
        {
            sb.Append("<div class=wrap><table><thead><tr>");
            foreach (var h in head) sb.Append("<th>").Append(E(h)).Append("</th>");
            sb.Append("</tr></thead><tbody>").Append(rows).Append("</tbody></table></div>");
        }
    }
}
