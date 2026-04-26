using FFmpeg.AutoGen;

namespace TabletDisplayServer.Encoding;

public sealed unsafe class SoftwareEncoder : IEncoder
{
    private AVCodecContext* _ctx = null;
    private AVFrame* _frame = null;
    private AVPacket* _packet = null;
    private SwsContext* _swsCtx = null;
    private bool _initialized;
    private long _pts;

    public string Name => "libx264 (software)";

    public bool TryInitialize(int width, int height, int fps, int bitrateKbps)
    {
        try
        {
            ffmpeg.avcodec_register_all();

            AVCodec* codec = ffmpeg.avcodec_find_encoder(AVCodecID.AV_CODEC_ID_H264);
            if (codec == null)
            {
                Console.WriteLine("[SoftwareEncoder] libx264 codec not found");
                return false;
            }

            _ctx = ffmpeg.avcodec_alloc_context3(codec);
            if (_ctx == null)
            {
                Console.WriteLine("[SoftwareEncoder] Failed to allocate codec context");
                return false;
            }

            _ctx->width = width;
            _ctx->height = height;
            _ctx->time_base = new AVRational { num = 1, den = fps };
            _ctx->framerate = new AVRational { num = fps, den = 1 };
            _ctx->bit_rate = bitrateKbps * 1000;
            _ctx->pix_fmt = AVPixelFormat.AV_PIX_FMT_YUV420P;
            _ctx->gop_size = 60;
            _ctx->max_b_frames = 0;
            _ctx->flags |= ffmpeg.AV_CODEC_FLAG_LOW_DELAY;

            ffmpeg.av_opt_set(_ctx->priv_data, "preset", "ultrafast", 0);
            ffmpeg.av_opt_set(_ctx->priv_data, "tune", "zerolatency", 0);
            ffmpeg.av_opt_set(_ctx->priv_data, "profile", "baseline", 0);

            int ret = ffmpeg.avcodec_open2(_ctx, codec, null);
            if (ret < 0)
            {
                Console.WriteLine($"[SoftwareEncoder] avcodec_open2 failed: {ret}");
                return false;
            }

            _frame = ffmpeg.av_frame_alloc();
            _frame->format = (int)AVPixelFormat.AV_PIX_FMT_YUV420P;
            _frame->width = width;
            _frame->height = height;
            ffmpeg.av_frame_get_buffer(_frame, 32);

            _packet = ffmpeg.av_packet_alloc();

            _swsCtx = ffmpeg.sws_getContext(
                width, height, AVPixelFormat.AV_PIX_FMT_BGRA,
                width, height, AVPixelFormat.AV_PIX_FMT_YUV420P,
                ffmpeg.SWS_BILINEAR, null, null, null);

            if (_swsCtx == null)
            {
                Console.WriteLine("[SoftwareEncoder] sws_getContext failed");
                return false;
            }

            _initialized = true;
            Console.WriteLine($"[SoftwareEncoder] Initialized: {width}x{height} @ {fps}fps, {bitrateKbps}kbps");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SoftwareEncoder] Init exception: {ex.Message}");
            return false;
        }
    }

    public byte[]? EncodeFrame(byte[] rgbaData, int width, int height, bool forceKeyframe)
    {
        if (!_initialized) return null;

        fixed (byte* src = rgbaData)
        {
            byte*[] srcData = { src, null, null, null };
            int[] srcLinesize = { width * 4, 0, 0, 0 };

            ffmpeg.av_frame_make_writable(_frame);

            fixed (byte** srcDataPtr = srcData)
            fixed (int* srcLinesizePtr = srcLinesize)
            {
                ffmpeg.sws_scale(_swsCtx, srcDataPtr, srcLinesizePtr, 0, height,
                    _frame->data, _frame->linesize);
            }
        }

        _frame->pts = _pts++;
        if (forceKeyframe)
            _frame->pict_type = AVPictureType.AV_PICTURE_TYPE_I;
        else
            _frame->pict_type = AVPictureType.AV_PICTURE_TYPE_NONE;

        int sendRet = ffmpeg.avcodec_send_frame(_ctx, _frame);
        if (sendRet < 0) return null;

        int recvRet = ffmpeg.avcodec_receive_packet(_ctx, _packet);
        if (recvRet < 0) return null;

        byte[] data = new byte[_packet->size];
        System.Runtime.InteropServices.Marshal.Copy((nint)_packet->data, data, 0, data.Length);
        ffmpeg.av_packet_unref(_packet);

        return data;
    }

    public void Dispose()
    {
        if (_swsCtx != null) { ffmpeg.sws_freeContext(_swsCtx); _swsCtx = null; }
        if (_frame != null) { fixed (AVFrame** f = &_frame) ffmpeg.av_frame_free(f); }
        if (_packet != null) { fixed (AVPacket** p = &_packet) ffmpeg.av_packet_free(p); }
        if (_ctx != null) { fixed (AVCodecContext** c = &_ctx) ffmpeg.avcodec_free_context(c); }
    }
}
