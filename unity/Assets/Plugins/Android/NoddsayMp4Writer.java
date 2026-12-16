// 웃음 하이라이트 MP4 저장(Android): HighlightSaver가 장면(RGBA, 위 줄부터)을 하나씩 넘기면 H.264로 압축해 MP4에 쓴다.
//   Android에 들어 있는 MediaCodec(영상 압축) · MediaMuxer(MP4 묶기)를 그대로 쓴다(따로 라이브러리 없음).
//   입력은 YUV420 Flexible(getInputImage) — 기기마다 다른 색 배치(행 간격 · 픽셀 간격)를 Image가 알려 줘서 그대로 따른다.
//   publish: 다 쓴 파일을 갤러리(동영상/Movies/noddsay)로 옮긴다(Android 10 이상, 권한 필요 없음). 9 이하는 앱 폴더 그대로 둔다.
package com.noddsay;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.media.Image;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.MediaMuxer;
import android.media.MediaScannerConnection;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.ByteBuffer;

public final class NoddsayMp4Writer {
    private static final long TIMEOUT_US = 10_000, STALL_MS = 3_000;
    private final MediaCodec codec;
    private final MediaMuxer muxer;
    private final MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
    private final int width, height, fps;
    private int track = -1;
    private boolean muxing, closed;

    public NoddsayMp4Writer(String path, int width, int height, int fps, int bitrate) throws Exception {
        this.width = width;
        this.height = height;
        this.fps = fps;
        MediaFormat format = MediaFormat.createVideoFormat(MediaFormat.MIMETYPE_VIDEO_AVC, width, height);
        format.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420Flexible);
        format.setInteger(MediaFormat.KEY_BIT_RATE, bitrate);
        format.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
        format.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);
        MediaCodec c = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC);
        MediaMuxer m = null;
        try {
            c.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            c.start();
            m = new MediaMuxer(path, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
        } catch (Exception e) {
            c.release();
            if (m != null) m.release();
            throw e;
        }
        codec = c;
        muxer = m;
    }

    // 장면 하나(RGBA, 위 줄부터, width * height * 4). index = 몇 번째 장면(시각 = index / fps).
    public void write(byte[] rgba, int index) throws Exception {
        int in = dequeueInput();
        Image image = codec.getInputImage(in);
        if (image == null) throw new IllegalStateException("인코더 입력 그림을 받지 못했어요");
        toYuv(rgba, image);
        int size = width * height * 3 / 2;
        codec.queueInputBuffer(in, 0, size, index * 1_000_000L / fps, 0);
        drain(false);
    }

    public void close() throws Exception {
        if (closed) return;
        closed = true;
        try {
            int in = dequeueInput();
            codec.queueInputBuffer(in, 0, 0, 0, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
            drain(true);
        } finally {
            try { codec.stop(); } catch (Exception ignored) { }
            codec.release();
            try { if (muxing) muxer.stop(); } finally { muxer.release(); }
        }
    }

    // 저장하지 않고 버림(실패했을 때)
    public void abort() {
        if (closed) return;
        closed = true;
        try { codec.stop(); } catch (Exception ignored) { }
        codec.release();
        try { if (muxing) muxer.stop(); } catch (Exception ignored) { }
        muxer.release();
    }

    // 빈 입력 칸을 받는다. 인코더가 멈춰 있으면 STALL_MS 뒤 예외(메인 스레드가 끝없이 돌지 않게).
    private int dequeueInput() {
        long deadline = System.currentTimeMillis() + STALL_MS;
        while (true) {
            int in = codec.dequeueInputBuffer(TIMEOUT_US);
            if (in >= 0) return in;
            drain(false);
            if (System.currentTimeMillis() > deadline) throw new IllegalStateException("인코더가 입력을 받지 않아요");
        }
    }

    // 나온 압축 결과를 MP4에 쓴다. 평소(end = false)는 기다리지 않고 지금 나온 것만, 끝(end = true)은 EOS까지(STALL_MS 넘으면 예외).
    private void drain(boolean end) {
        long deadline = System.currentTimeMillis() + STALL_MS;
        while (true) {
            int out = codec.dequeueOutputBuffer(info, end ? TIMEOUT_US : 0);
            if (out == MediaCodec.INFO_TRY_AGAIN_LATER) {
                if (!end) return;
                if (System.currentTimeMillis() > deadline) throw new IllegalStateException("인코더가 끝을 내보내지 않아요");
                continue;
            }
            if (out == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                track = muxer.addTrack(codec.getOutputFormat());
                muxer.start();
                muxing = true;
                continue;
            }
            if (out < 0) continue;
            ByteBuffer data = codec.getOutputBuffer(out);
            boolean config = (info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0;
            if (data != null && info.size > 0 && !config && muxing) {
                data.position(info.offset);
                data.limit(info.offset + info.size);
                muxer.writeSampleData(track, data, info);
            }
            boolean eos = (info.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0;
            codec.releaseOutputBuffer(out, false);
            if (eos) return;
        }
    }

    // RGBA(위 줄부터) → YUV420(BT.601 제한 범위). U · V는 2x2 묶음의 왼쪽 위 화소로 정한다.
    private void toYuv(byte[] rgba, Image image) {
        Image.Plane[] planes = image.getPlanes();
        ByteBuffer yBuf = planes[0].getBuffer(), uBuf = planes[1].getBuffer(), vBuf = planes[2].getBuffer();
        int yRow = planes[0].getRowStride(), yPix = planes[0].getPixelStride();
        int uRow = planes[1].getRowStride(), uPix = planes[1].getPixelStride();
        int vRow = planes[2].getRowStride(), vPix = planes[2].getPixelStride();
        for (int y = 0; y < height; y++) {
            int s = y * width * 4;
            int yo = y * yRow;
            boolean chromaRow = (y & 1) == 0;
            for (int x = 0; x < width; x++, s += 4) {
                int r = rgba[s] & 0xff, g = rgba[s + 1] & 0xff, b = rgba[s + 2] & 0xff;
                yBuf.put(yo + x * yPix, (byte) (((66 * r + 129 * g + 25 * b + 128) >> 8) + 16));
                if (chromaRow && (x & 1) == 0) {
                    int cx = x >> 1, cy = y >> 1;
                    uBuf.put(cy * uRow + cx * uPix, (byte) (((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128));
                    vBuf.put(cy * vRow + cx * vPix, (byte) (((112 * r - 94 * g - 18 * b + 128) >> 8) + 128));
                }
            }
        }
    }

    // 다 쓴 MP4를 갤러리로 옮긴다. 옮긴 곳(사람이 읽는 경로)을 돌려준다.
    // Android 9 이하: 저장소 권한 없이 쓸 수 있는 앱 동영상 폴더(Android/data/<앱>/files/Movies/noddsay)로 옮기고 미디어 검색에 알린다.
    public static String publish(Context context, String path, String name) throws Exception {
        if (Build.VERSION.SDK_INT < 29) {
            File dir = new File(context.getExternalFilesDir(Environment.DIRECTORY_MOVIES), "noddsay");
            if (!dir.isDirectory() && !dir.mkdirs()) throw new IllegalStateException("저장 폴더를 만들지 못했어요");
            File dst = new File(dir, name);
            try (InputStream in = new FileInputStream(path); OutputStream out = new FileOutputStream(dst)) {
                byte[] buf = new byte[64 * 1024];
                int n;
                while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
            }
            new File(path).delete();
            MediaScannerConnection.scanFile(context, new String[] { dst.getAbsolutePath() }, new String[] { "video/mp4" }, null);
            return dst.getAbsolutePath();
        }
        String folder = Environment.DIRECTORY_MOVIES + "/noddsay";
        ContentValues values = new ContentValues();
        values.put(MediaStore.MediaColumns.DISPLAY_NAME, name);
        values.put(MediaStore.MediaColumns.MIME_TYPE, "video/mp4");
        values.put(MediaStore.MediaColumns.RELATIVE_PATH, folder);
        values.put(MediaStore.MediaColumns.IS_PENDING, 1);
        ContentResolver resolver = context.getContentResolver();
        Uri uri = resolver.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, values);
        if (uri == null) throw new IllegalStateException("갤러리에 자리를 만들지 못했어요");
        try {
            try (InputStream in = new FileInputStream(path); OutputStream out = resolver.openOutputStream(uri)) {
                if (out == null) throw new IllegalStateException("갤러리 파일을 열지 못했어요");
                byte[] buf = new byte[64 * 1024];
                int n;
                while ((n = in.read(buf)) > 0) out.write(buf, 0, n);
            }
            values.clear();
            values.put(MediaStore.MediaColumns.IS_PENDING, 0);
            resolver.update(uri, values, null, null);
        } catch (Exception e) {
            resolver.delete(uri, null, null);
            throw e;
        }
        new File(path).delete();
        return folder + "/" + name;
    }
}
