// 웃음 하이라이트를 MP4(H.264)로 저장한다 — Windows에 들어 있는 Media Foundation(영상 변환 기능)을 그대로 불러 쓴다(따로 설치 · 라이브러리 없음).
//   저장 위치: 다운로드\noddsay-날짜-시각-N팀.mp4 (그 PC에만, 서버로 보내지 않음).
//   화면은 재생과 같음(HighlightPlayer: 그 팀 쪽 절반, 거울), 초당 30장, 약 2Mbps(10초 약 2.5MB).
//   저장은 여러 장면에 나눠서 한다(한 번에 몇 장씩, 게임이 멈추지 않게). 끝나면 done(저장한 경로), 못 하면 done(null).
// Windows(에디터 · 빌드)와 Android. 그 밖의 운영체제에서는 바로 done(null).
//   Android: Assets/Plugins/Android/NoddsayMp4Writer.java(MediaCodec)로 앱 임시 폴더에 쓴 뒤 갤러리(동영상/Movies/noddsay)로 옮긴다.
//   폰 인코더 크기 제약 때문에 가로 · 세로를 16의 배수로 가운데를 잘라 쓰고(몇 줄), 한 번에 2장씩만 넘겨 화면이 덜 끊기게 한다.
using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Noddsay.Motion
{
    public sealed class HighlightSaver : MonoBehaviour
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        const int Fps = 30, Bitrate = 2_000_000, FramesPerUpdate = 2;
#else
        const int Fps = 30, Bitrate = 2_000_000, FramesPerUpdate = 6;
#endif
        public static string LastError { get; private set; }

        // 한 팀 하이라이트를 저장한다. done은 메인 스레드에서 한 번 불린다.
        public static void Save(Highlight highlight, Action<string> done)
        {
            if (highlight == null || highlight.Clips.Count == 0) { LastError = "하이라이트가 없어요"; done?.Invoke(null); return; }
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN || UNITY_ANDROID
            var go = new GameObject("Highlight Saver");
            DontDestroyOnLoad(go);
            go.AddComponent<HighlightSaver>().StartCoroutine(go.GetComponent<HighlightSaver>().Run(highlight, done));
#else
            LastError = "MP4 저장은 Windows · Android에서만 돼요";
            done?.Invoke(null);
#endif
        }

        // 기다려서 한 번에 저장(시험 · 에디터용, 10초에 수 초 걸려 게임 중에는 Save를 쓴다). 저장한 경로, 못 하면 null.
        public static string SaveNow(Highlight highlight)
        {
            if (highlight == null || highlight.Clips.Count == 0) { LastError = "하이라이트가 없어요"; return null; }
            string result = null;
            var go = new GameObject("Highlight Saver");
            var run = go.AddComponent<HighlightSaver>().Run(highlight, p => result = p);
            while (run.MoveNext()) { }
            return result;
        }

        // 저장 폴더: 사용자 다운로드 폴더 바로 아래(2026-11-06 팀 결정, S15P31A206-223). 사용자가 다운로드 폴더를 옮겼어도 Windows가 아는 그 위치를 쓰고,
        // 못 찾으면 사용자 폴더\Downloads.
        public static string FolderPath => s_Folder ??= DownloadsFolder();
        static string s_Folder;

        static string DownloadsFolder()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0) // FOLDERID_Downloads
                {
                    try { var known = Marshal.PtrToStringUni(p); if (!string.IsNullOrEmpty(known)) return known; }
                    finally { Marshal.FreeCoTaskMem(p); }
                }
            }
            catch (Exception) { }
#endif
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);
#endif

        static void Kill(UnityEngine.Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        IEnumerator Run(Highlight hl, Action<string> done)
        {
            string path = null;
            var player = gameObject.AddComponent<HighlightPlayer>();
            player.enabled = false; // 시간은 여기서 1/30초씩 직접 넘긴다
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidMp4Writer writer = null;
            string name = null;
            int ew = 0, eh = 0; // 인코더에 넣는 크기(16의 배수)
#else
            Mp4Writer writer = null;
#endif
            Texture2D shot = null;
            byte[] bgra = null;
            var ok = player.Play(hl, false);
            var n = 0;
            while (ok)
            {
                try
                {
                    var rt = (RenderTexture)player.Texture;
                    if (writer == null)
                    {
#if UNITY_ANDROID && !UNITY_EDITOR
                        ew = rt.width & ~15;
                        eh = rt.height & ~15;
                        name = $"noddsay-{DateTime.Now:yyyyMMdd-HHmmss}-{hl.Team + 1}팀.mp4";
                        path = Path.Combine(Application.temporaryCachePath, name);
                        writer = new AndroidMp4Writer(path, ew, eh, Fps, Bitrate);
                        bgra = new byte[ew * eh * 4]; // Android는 RGBA(위 줄부터)
#else
                        Directory.CreateDirectory(FolderPath);
                        path = Path.Combine(FolderPath, $"noddsay-{DateTime.Now:yyyyMMdd-HHmmss}-{hl.Team + 1}팀.mp4");
                        writer = new Mp4Writer(path, rt.width, rt.height, Fps, Bitrate);
                        bgra = new byte[rt.width * rt.height * 4];
#endif
                        shot = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                    }
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    shot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    RenderTexture.active = prev;
#if UNITY_ANDROID && !UNITY_EDITOR
                    ToRgbaTopDownCrop(shot.GetRawTextureData<byte>(), bgra, rt.width, rt.height, ew, eh);
#else
                    ToBgraTopDown(shot.GetRawTextureData<byte>(), bgra, rt.width, rt.height);
#endif
                    writer.Write(bgra, n++);
                    if (!player.IsPlaying) break;
                    player.Advance(1f / Fps);
                }
                catch (Exception e)
                {
                    LastError = e.Message;
                    Debug.LogWarning("HighlightSaver: MP4 저장 실패 " + e.Message);
                    ok = false;
                    break;
                }
                if (n % FramesPerUpdate == 0) yield return null;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            // 다 썼으면 닫고 갤러리로 옮김(옮긴 뒤 path = 사람이 읽는 갤러리 위치). 실패했으면 버림.
            try
            {
                if (ok && writer != null) { writer.Close(); path = AndroidMp4Writer.Publish(path, name); }
                else writer?.Abort();
            }
            catch (Exception e) { LastError = e.Message; Debug.LogWarning("HighlightSaver: MP4 저장 실패 " + e.Message); ok = false; }
            finally { writer?.Dispose(); }
#else
            try { writer?.Close(); }
            catch (Exception e) { LastError = e.Message; ok = false; }
#endif
            if (shot != null) Kill(shot);
            player.Stop();
            if (!ok && path != null) { try { File.Delete(path); } catch (Exception) { } }
            if (ok) LastError = null;
            done?.Invoke(ok ? path : null);
            Kill(gameObject);
        }

        // Unity가 읽은 그림(RGBA, 아래 줄부터) → Media Foundation RGB32(B G R X, 위 줄부터)
        static void ToBgraTopDown(Unity.Collections.NativeArray<byte> src, byte[] dst, int w, int h)
        {
            var row = w * 4;
            for (var y = 0; y < h; y++)
            {
                int s = (h - 1 - y) * row, d = y * row;
                for (var x = 0; x < row; x += 4)
                {
                    dst[d + x] = src[s + x + 2];
                    dst[d + x + 1] = src[s + x + 1];
                    dst[d + x + 2] = src[s + x];
                    dst[d + x + 3] = 255;
                }
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Unity가 읽은 그림(RGBA, 아래 줄부터, w x h) → 가운데 ew x eh를 RGBA 위 줄부터로(NoddsayMp4Writer 입력)
        static void ToRgbaTopDownCrop(Unity.Collections.NativeArray<byte> src, byte[] dst, int w, int h, int ew, int eh)
        {
            int ox = (w - ew) / 2, oy = (h - eh) / 2, row = ew * 4;
            for (var y = 0; y < eh; y++)
            {
                var s = ((h - 1 - (y + oy)) * w + ox) * 4;
                Unity.Collections.NativeArray<byte>.Copy(src, s, dst, y * row, row);
            }
        }

        // ---- Android MediaCodec(Assets/Plugins/Android/NoddsayMp4Writer.java)로 H.264 MP4 쓰기 ----
        sealed class AndroidMp4Writer : IDisposable
        {
            readonly AndroidJavaObject m_Java;

            public AndroidMp4Writer(string path, int w, int h, int fps, int bitrate) =>
                m_Java = new AndroidJavaObject("com.noddsay.NoddsayMp4Writer", path, w, h, fps, bitrate);

            // byte[]를 그대로 넘기면 Unity가 장면마다 "byte 배열 변환" 경고를 남길 수 있어 sbyte[]로 본다(복사 없음, 같은 메모리)
            public void Write(byte[] rgba, int index) => m_Java.Call("write", (sbyte[])(Array)rgba, index);
            public void Close() => m_Java.Call("close");
            public void Abort() => m_Java.Call("abort");
            public void Dispose() => m_Java.Dispose();

            // 다 쓴 파일을 갤러리로 옮기고, 옮긴 곳을 돌려준다(Android 9 이하는 그대로 둔 파일 경로)
            public static string Publish(string path, string name)
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var java = new AndroidJavaClass("com.noddsay.NoddsayMp4Writer");
                return java.CallStatic<string>("publish", activity, path, name);
            }
        }
#endif

        // ---- Media Foundation 싱크 라이터로 H.264 MP4 쓰기(입력 RGB32는 Windows가 알아서 바꿔 넣음) ----
        sealed class Mp4Writer
        {
            readonly IMFSinkWriter m_Writer;
            readonly int m_Stream, m_Bytes;
            readonly long m_Duration;
            bool m_Closed;

            public Mp4Writer(string path, int w, int h, int fps, int bitrate)
            {
                Check(MF.MFStartup(MF.Version, 0), "MFStartup");
                Check(MF.MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out m_Writer), "싱크 라이터");
                Check(MF.MFCreateMediaType(out var outType), "출력 형식");
                outType.SetGUID(MF.MT_MAJOR_TYPE, MF.MediaType_Video);
                outType.SetGUID(MF.MT_SUBTYPE, MF.VideoFormat_H264);
                outType.SetUINT32(MF.MT_AVG_BITRATE, bitrate);
                outType.SetUINT32(MF.MT_INTERLACE_MODE, 2); // 순차 주사
                outType.SetUINT64(MF.MT_FRAME_SIZE, ((long)w << 32) | (uint)h);
                outType.SetUINT64(MF.MT_FRAME_RATE, ((long)fps << 32) | 1);
                outType.SetUINT64(MF.MT_PIXEL_ASPECT_RATIO, (1L << 32) | 1);
                m_Writer.AddStream(outType, out m_Stream);
                Check(MF.MFCreateMediaType(out var inType), "입력 형식");
                inType.SetGUID(MF.MT_MAJOR_TYPE, MF.MediaType_Video);
                inType.SetGUID(MF.MT_SUBTYPE, MF.VideoFormat_RGB32);
                inType.SetUINT32(MF.MT_INTERLACE_MODE, 2);
                inType.SetUINT32(MF.MT_DEFAULT_STRIDE, w * 4); // 양수 = 위 줄부터
                inType.SetUINT64(MF.MT_FRAME_SIZE, ((long)w << 32) | (uint)h);
                inType.SetUINT64(MF.MT_FRAME_RATE, ((long)fps << 32) | 1);
                inType.SetUINT64(MF.MT_PIXEL_ASPECT_RATIO, (1L << 32) | 1);
                m_Writer.SetInputMediaType(m_Stream, inType, IntPtr.Zero);
                m_Writer.BeginWriting();
                Marshal.ReleaseComObject(outType);
                Marshal.ReleaseComObject(inType);
                m_Bytes = w * h * 4;
                m_Duration = 10_000_000L / fps; // 100ns 단위
            }

            public void Write(byte[] bgra, int index)
            {
                Check(MF.MFCreateMemoryBuffer(m_Bytes, out var buffer), "버퍼");
                buffer.Lock(out var ptr, out _, out _);
                Marshal.Copy(bgra, 0, ptr, m_Bytes);
                buffer.Unlock();
                buffer.SetCurrentLength(m_Bytes);
                Check(MF.MFCreateSample(out var sample), "샘플");
                sample.AddBuffer(buffer);
                sample.SetSampleTime(index * m_Duration);
                sample.SetSampleDuration(m_Duration);
                m_Writer.WriteSample(m_Stream, sample);
                Marshal.ReleaseComObject(sample);
                Marshal.ReleaseComObject(buffer);
            }

            public void Close()
            {
                if (m_Closed) return;
                m_Closed = true;
                try { m_Writer.DoFinalize(); }
                finally
                {
                    Marshal.ReleaseComObject(m_Writer);
                    MF.MFShutdown();
                }
            }

            static void Check(int hr, string what)
            {
                if (hr < 0) throw new InvalidOperationException($"{what} 실패(0x{hr:X8})");
            }
        }

        static class MF
        {
            public const int Version = 0x00020070; // MF_VERSION
            [DllImport("mfplat.dll")] public static extern int MFStartup(int version, int flags);
            [DllImport("mfplat.dll")] public static extern int MFShutdown();
            [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType type);
            [DllImport("mfplat.dll")] public static extern int MFCreateSample(out IMFSample sample);
            [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int maxLength, out IMFMediaBuffer buffer);
            [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)]
            public static extern int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IntPtr attributes, out IMFSinkWriter writer);

            public static readonly Guid MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
            public static readonly Guid MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
            public static readonly Guid MT_AVG_BITRATE = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
            public static readonly Guid MT_INTERLACE_MODE = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
            public static readonly Guid MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
            public static readonly Guid MT_FRAME_RATE = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
            public static readonly Guid MT_PIXEL_ASPECT_RATIO = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
            public static readonly Guid MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
            public static readonly Guid MediaType_Video = new("73646976-0000-0010-8000-00aa00389b71");
            public static readonly Guid VideoFormat_H264 = new("34363248-0000-0010-8000-00aa00389b71");
            public static readonly Guid VideoFormat_RGB32 = new("00000016-0000-0010-8000-00aa00389b71");
        }

        // COM 인터페이스: 쓰는 함수까지만 순서대로 적는다(안 쓰는 칸은 이름만 — 표 위치만 맞으면 됨)
        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
            void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
            void SetDouble();
            void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare(); void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems(); void SetUINT32(); void SetUINT64(); void SetDouble(); void SetGUID(); void SetString();
            void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore(); void GetCount(); void GetItemByIndex(); void CopyAllItems();
            void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime();
            void SetSampleTime(long time);
            void GetSampleDuration();
            void SetSampleDuration(long duration);
            void GetBufferCount(); void GetBufferByIndex(); void ConvertToContiguousBuffer();
            void AddBuffer(IMFMediaBuffer buffer);
        }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaBuffer
        {
            void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
            void Unlock();
            void GetCurrentLength(out int length);
            void SetCurrentLength(int length);
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSinkWriter
        {
            void AddStream(IMFMediaType targetType, out int streamIndex);
            void SetInputMediaType(int streamIndex, IMFMediaType inputType, IntPtr encodingParameters);
            void BeginWriting();
            void WriteSample(int streamIndex, IMFSample sample);
            void SendStreamTick(); void PlaceMarker(); void NotifyEndOfSegment(); void Flush();
            void DoFinalize(); // IMFSinkWriter::Finalize
        }
    }
}
