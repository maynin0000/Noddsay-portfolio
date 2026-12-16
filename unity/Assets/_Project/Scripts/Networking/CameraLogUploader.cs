// 카메라 진단 로그(경기 요약 JSON + gzip 원본 CSV)를 서버 PUT /users/me/camera-logs/{경기 ID}로 보낸다(docs/api/camera-logs.md, S15P31A206-215).
// 수집은 늘 켜짐(끄기 없음, 2026-11-06 팀 결정, S15P31A206-223): 카메라 입력 경기마다 카메라 모듈(CameraMotionSource)이 기록해 여기 대기열에 넣는다.
// 로그인한 계정이 있어야 기록한다(그 계정으로만 보냄). 로그인하지 않은 앱은 기록하지 않는다.
//   대기열: persistentDataPath/camera-logs/outbox/<계정>/<경기 ID>.json (+ .csv.gz). 로그인한 그 계정 것만 보내고, 다른 계정 것은 그 계정이 다시 로그인할 때까지 둔다.
//   성공(200 · 201) → PC 사본 지움. 401 · 403 → 멈춤(다음 경기 끝에 다시). 429 → Retry-After(없으면 60초)만큼 기다림.
//   네트워크 · 5xx · 404(서버 배포 전) → 30초부터 두 배씩(최대 10분) 기다렸다 다시.
//   400 · 409 · 410 · 413 · 415 → 같은 파일을 다시 보내도 안 되므로 까닭을 남기고 지움.
//   PC 대기열은 최대 20판 · 100MiB(넘으면 오래된 것부터 지움). 로그아웃하면 그 계정 대기열을 지운다.
// 게임 진행 · 업적 저장과 상관없다(못 보내도 게임은 그대로).
using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Noddsay.Core;
using UnityEngine;

namespace Noddsay.Networking
{
    public static class CameraLogUploader
    {
        const int MaxQueue = 20;
        const long MaxQueueBytes = 100L << 20, MaxGzipBytes = 5L << 20;
        const int FirstBackoffSeconds = 30, MaxBackoffSeconds = 600;

        sealed class UploadResult { public bool stored, duplicate, logStored; }

        static readonly object s_Lock = new();
        static string s_Root, s_Staging;
        static bool s_Running, s_Loaded;
        static CancellationTokenSource s_Cts;
        static AuthSessionManager s_Hooked;

        public static string LastResult { get; private set; } = ""; // 상태 표시용(개발 패널)
        public static int Queued { get { lock (s_Lock) return Directory.Exists(s_Root) ? Directory.GetFiles(s_Root, "*.json", SearchOption.AllDirectories).Length : 0; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            s_Loaded = false;
            Load();
            // 경기 중에 꺼진 게임의 반쯤 쓴 기록은 버린다(시작할 때는 쓰는 중인 경기가 없음)
            try { if (Directory.Exists(s_Staging)) Directory.Delete(s_Staging, true); } catch (Exception) { }
            Application.quitting += () => s_Cts?.Cancel();
            Kick();
        }

        static void Load()
        {
            if (s_Loaded) return;
            s_Loaded = true;
            var root = Path.Combine(Application.persistentDataPath, "camera-logs");
            s_Root = Path.Combine(root, "outbox");
            s_Staging = Path.Combine(root, "staging");
        }

        static void Hook()
        {
            var auth = AppSession.Auth;
            if (auth == null || ReferenceEquals(auth, s_Hooked)) return;
            if (s_Hooked != null) s_Hooked.SignedOut -= OnSignedOut;
            auth.SignedOut += OnSignedOut;
            s_Hooked = auth;
        }

        // 경기 출발: 로그인했으면 그 계정과 원본을 쓸 파일 경로. 메인 스레드에서.
        public static bool TryBegin(Guid eventId, out string userId, out string csvPath)
        {
            Load();
            Hook();
            csvPath = null;
            userId = AppSession.Auth?.CurrentUser?.userId;
            if (string.IsNullOrEmpty(userId)) return false;
            try
            {
                Directory.CreateDirectory(s_Staging);
                csvPath = Path.Combine(s_Staging, eventId.ToString("D") + ".csv");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("CameraLogUploader: 기록 폴더를 못 만들었어요 " + e.Message);
                return false;
            }
        }

        // 경기 끝: 원본을 gzip으로 묶어 대기열에 넣고 보내기 시작한다(압축은 다른 스레드). 메인 스레드에서.
        // head: 원본 앞에 붙일 줄(튜토리얼 로그의 #meta · 헤더 — 이어진 경기 ID를 안 뒤에 정해서, S15P31A206-284). 없으면 null.
        public static void Enqueue(string userId, Guid eventId, string summaryJson, string csvPath, string head = null)
        {
            Load();
            if (string.IsNullOrEmpty(userId) || summaryJson == null) { Discard(csvPath); return; }
            var dir = UserDir(userId);
            var id = eventId.ToString("D");
            var main = TaskScheduler.FromCurrentSynchronizationContext();
            Task.Run(() => Package(dir, id, summaryJson, csvPath, head))
                .ContinueWith(t =>
                {
                    if (t.Exception != null) Debug.LogWarning("CameraLogUploader: 대기열에 못 넣었어요 " + t.Exception.GetBaseException().Message);
                    Kick();
                }, main);
        }

        // 경기를 기록하지 않기로 함(중간에 수집을 끔 등): 쓰던 원본을 지운다
        public static void Discard(string csvPath)
        {
            try { if (csvPath != null && File.Exists(csvPath)) File.Delete(csvPath); } catch (Exception) { }
        }

        static void Package(string dir, string id, string summaryJson, string csvPath, string head)
        {
            lock (s_Lock)
            {
                Directory.CreateDirectory(dir);
                var gz = Path.Combine(dir, id + ".csv.gz");
                if (csvPath != null && File.Exists(csvPath))
                {
                    var tmp = gz + ".tmp";
                    using (var input = File.OpenRead(csvPath))
                    using (var output = File.Create(tmp))
                    using (var zip = new GZipStream(output, System.IO.Compression.CompressionLevel.Optimal))
                    {
                        if (head != null)
                        {
                            var bytes = new System.Text.UTF8Encoding(false).GetBytes(head);
                            zip.Write(bytes, 0, bytes.Length);
                        }
                        input.CopyTo(zip);
                    }
                    if (new FileInfo(tmp).Length > MaxGzipBytes) GzipWithoutJoints(csvPath, tmp, head); // 5MiB 넘음: 관절(J) 줄을 빼고 다시(S15P31A206-258)
                    if (new FileInfo(tmp).Length > MaxGzipBytes) File.Delete(tmp); // 그래도 넘음: 요약만 보낸다
                    else Replace(tmp, gz);
                    File.Delete(csvPath);
                }
                var json = Path.Combine(dir, id + ".json");
                File.WriteAllText(json + ".tmp", summaryJson, new System.Text.UTF8Encoding(false));
                Replace(json + ".tmp", json); // .json이 생기면 보낼 준비가 끝난 것
                Prune();
            }
        }

        // 아주 긴 경기: 관절 좌표 줄(두 번째 칸 J)만 빼고 나머지(판정 결과 · 요청 · 근접 점수)는 그대로 압축한다
        static void GzipWithoutJoints(string csvPath, string tmp, string head)
        {
            using var reader = new StreamReader(csvPath, new System.Text.UTF8Encoding(false));
            using var output = File.Create(tmp);
            using var zip = new GZipStream(output, System.IO.Compression.CompressionLevel.Optimal);
            using var writer = new StreamWriter(zip, new System.Text.UTF8Encoding(false)) { NewLine = "\n" };
            if (head != null) writer.Write(head);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var comma = line.IndexOf(',');
                if (comma >= 0 && string.CompareOrdinal(line, comma + 1, "J,", 0, 2) == 0) continue;
                writer.WriteLine(line);
            }
        }

        static void Replace(string from, string to)
        {
            if (File.Exists(to)) File.Delete(to);
            File.Move(from, to);
        }

        // 최대 20판 · 100MiB: 오래된 것부터 지운다(모든 계정을 합쳐서)
        static void Prune()
        {
            if (!Directory.Exists(s_Root)) return;
            var files = new DirectoryInfo(s_Root).GetFiles("*.json", SearchOption.AllDirectories);
            Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
            long bytes = 0;
            foreach (var f in files) bytes += f.Length + Size(GzipOf(f.FullName));
            for (var i = 0; i < files.Length && (files.Length - i > MaxQueue || bytes > MaxQueueBytes); i++)
            {
                bytes -= files[i].Length + Size(GzipOf(files[i].FullName));
                Remove(files[i].FullName);
            }
        }

        static FileInfo GzipOf(string json) => new(json.Substring(0, json.Length - ".json".Length) + ".csv.gz");
        static long Size(FileInfo f) => f.Exists ? f.Length : 0;

        static void Remove(string json)
        {
            try { File.Delete(json); } catch (Exception) { }
            try { var gz = GzipOf(json); if (gz.Exists) gz.Delete(); } catch (Exception) { }
        }

        static string UserDir(string userId)
        {
            var safe = new System.Text.StringBuilder();
            foreach (var c in userId)
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') safe.Append(c);
            return Path.Combine(s_Root, safe.Length > 0 ? safe.ToString() : "unknown");
        }

        static void OnSignedOut(string userId)
        {
            lock (s_Lock)
                try { var dir = UserDir(userId); if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
        }

        // 보내기를 시작한다(이미 보내는 중이면 그대로). 메인 스레드에서.
        public static void Kick()
        {
            Load();
            Hook();
            if (s_Running || !Application.isPlaying) return;
            s_Running = true;
            s_Cts?.Dispose();
            s_Cts = new CancellationTokenSource();
            _ = RunAsync(s_Cts.Token);
        }

        static string Oldest(string userId)
        {
            lock (s_Lock)
            {
                var dir = UserDir(userId);
                if (!Directory.Exists(dir)) return null;
                var files = new DirectoryInfo(dir).GetFiles("*.json");
                if (files.Length == 0) return null;
                Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
                return files[0].FullName;
            }
        }

        static async Task RunAsync(CancellationToken ct)
        {
            var backoff = FirstBackoffSeconds;
            try
            {
                while (!ct.IsCancellationRequested && Application.isPlaying)
                {
                    var auth = AppSession.Auth;
                    var user = auth?.CurrentUser?.userId;
                    if (user == null) return; // 로그인 전: 다음 경기 끝에 다시
                    var json = Oldest(user);
                    if (json == null) return;
                    var id = Path.GetFileNameWithoutExtension(json);
                    byte[] summary, gz;
                    lock (s_Lock)
                    {
                        summary = File.ReadAllBytes(json);
                        var gzFile = GzipOf(json);
                        gz = gzFile.Exists ? File.ReadAllBytes(gzFile.FullName) : null;
                    }
                    try
                    {
                        var r = await auth.SendContentAsync<UploadResult>("PUT", "/users/me/camera-logs/" + id, () => Body(summary, gz), ct);
                        lock (s_Lock) Remove(json);
                        LastResult = $"보냄 {id} (stored {r.stored} · duplicate {r.duplicate} · log {r.logStored})";
                        backoff = FirstBackoffSeconds;
                    }
                    catch (ApiException e) when (e.StatusCode is 400 or 409 or 410 or 413 or 415)
                    {
                        lock (s_Lock) Remove(json);
                        LastResult = $"서버가 거절해 지움 {id}: {e.StatusCode} {e.Error?.code}";
                        Debug.LogWarning("CameraLogUploader: " + LastResult);
                    }
                    catch (ApiException e) when (e.StatusCode is 401 or 403)
                    {
                        LastResult = $"로그인 확인 필요({e.StatusCode} {e.Error?.code}) · 다음 경기 끝에 다시";
                        return;
                    }
                    catch (ApiException e) when (e.StatusCode == 429)
                    {
                        LastResult = "요청이 많아 잠시 기다림";
                        await Task.Delay(e.RetryAfter ?? TimeSpan.FromSeconds(60), ct);
                    }
                    catch (Exception e) when (!ct.IsCancellationRequested)
                    {
                        // 네트워크 · 시간 초과 · 5xx · 404(서버 배포 전) 등: 조금 뒤 다시
                        LastResult = $"못 보냄({(e is ApiException a ? a.StatusCode + " " + a.Error?.code : e.GetType().Name)}) · {backoff}초 뒤 다시";
                        await Task.Delay(TimeSpan.FromSeconds(backoff), ct);
                        backoff = Math.Min(MaxBackoffSeconds, backoff * 2);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogWarning("CameraLogUploader: " + e.Message); }
            finally { s_Running = false; }
        }

        // multipart: summary(application/json, 필수) · log(application/gzip, 있으면). 다시 보낼 때도 같은 바이트(서버가 gzip 해시로 중복을 가림)
        static HttpContent Body(byte[] summary, byte[] gz)
        {
            var body = new MultipartFormDataContent("noddsay-" + Guid.NewGuid().ToString("N"));
            body.Add(Part(summary, "application/json", "summary", null));
            if (gz != null) body.Add(Part(gz, "application/gzip", "log", "log.csv.gz"));
            return body;
        }

        static HttpContent Part(byte[] bytes, string type, string name, string fileName)
        {
            var c = new ByteArrayContent(bytes);
            c.Headers.ContentType = new MediaTypeHeaderValue(type);
            c.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"" + name + "\"" };
            if (fileName != null) c.Headers.ContentDisposition.FileName = "\"" + fileName + "\"";
            return c;
        }
    }
}
