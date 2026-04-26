package com.tabletdisplay.decoder

import android.media.MediaCodec
import android.media.MediaFormat
import android.util.Log
import android.view.Surface
import java.util.concurrent.atomic.AtomicLong

private const val TAG = "H264Decoder"
private const val MIME = "video/avc"
private const val TIMEOUT_US = 0L

class H264Decoder(
    private val surface: Surface,
    private val width: Int,
    private val height: Int,
    private val onDecodeLatency: (Long) -> Unit
) {
    private var codec: MediaCodec? = null
    private var configured = false
    private val lastDecodeLatencyMs = AtomicLong(0)

    fun initialize() {
        val format = MediaFormat.createVideoFormat(MIME, width, height)
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 1920 * 1080 * 2)

        val c = MediaCodec.createDecoderByType(MIME)
        c.setCallback(object : MediaCodec.Callback() {
            override fun onInputBufferAvailable(codec: MediaCodec, index: Int) {
                // Buffers are fed externally via queueFrame
            }

            override fun onOutputBufferAvailable(
                codec: MediaCodec,
                index: Int,
                info: MediaCodec.BufferInfo
            ) {
                val renderTime = System.currentTimeMillis()
                val render = (info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) == 0
                codec.releaseOutputBuffer(index, render)
            }

            override fun onError(codec: MediaCodec, e: MediaCodec.CodecException) {
                Log.e(TAG, "Codec error: ${e.message}, recoverable=${e.isRecoverable}")
                if (e.isRecoverable) codec.reset() else reinitialize()
            }

            override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) {
                Log.i(TAG, "Output format changed: $format")
            }
        })

        c.configure(format, surface, null, 0)
        c.start()
        codec = c
        configured = true
        Log.i(TAG, "H264Decoder initialized: ${width}x${height}")
    }

    private fun reinitialize() {
        Log.w(TAG, "Reinitializing decoder after unrecoverable error")
        try { codec?.release() } catch (_: Exception) {}
        codec = null
        configured = false
        initialize()
    }

    fun queueFrame(data: ByteArray, timestampUs: Long) {
        val c = codec ?: return
        if (!configured) return

        val submitTime = System.currentTimeMillis()

        try {
            val index = c.dequeueInputBuffer(TIMEOUT_US)
            if (index < 0) {
                Log.d(TAG, "No input buffer available, dropping frame")
                return
            }

            val buf = c.getInputBuffer(index) ?: run {
                Log.e(TAG, "getInputBuffer returned null for index $index")
                return
            }

            buf.clear()
            if (data.size > buf.capacity()) {
                Log.w(TAG, "Frame too large for buffer: ${data.size} > ${buf.capacity()}")
                c.queueInputBuffer(index, 0, 0, timestampUs, 0)
                return
            }

            buf.put(data)
            c.queueInputBuffer(index, 0, data.size, timestampUs, 0)

            val latency = System.currentTimeMillis() - submitTime
            onDecodeLatency(latency)
        } catch (e: IllegalStateException) {
            Log.e(TAG, "queueFrame error: ${e.message}")
        }
    }

    fun release() {
        try {
            codec?.stop()
            codec?.release()
        } catch (e: Exception) {
            Log.e(TAG, "Release error: ${e.message}")
        }
        codec = null
        configured = false
    }
}
