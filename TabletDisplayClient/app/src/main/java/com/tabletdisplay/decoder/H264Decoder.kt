package com.tabletdisplay.decoder

import android.media.MediaCodec
import android.media.MediaFormat
import android.util.Log
import android.view.Surface
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

private const val TAG = "H264Decoder"
private const val MIME = "video/avc"
private const val BUFFER_WAIT_MS = 16L  // one frame at 60fps

class H264Decoder(
    private val surface: Surface,
    private val width: Int,
    private val height: Int,
    private val onDecodeLatency: (Long) -> Unit
) {
    private var codec: MediaCodec? = null
    private val inputBufferQueue = LinkedBlockingQueue<Int>(32)

    fun initialize() {
        val format = MediaFormat.createVideoFormat(MIME, width, height)
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 1920 * 1080 * 2)

        val c = MediaCodec.createDecoderByType(MIME)
        c.setCallback(object : MediaCodec.Callback() {
            override fun onInputBufferAvailable(codec: MediaCodec, index: Int) {
                inputBufferQueue.offer(index)
            }

            override fun onOutputBufferAvailable(
                codec: MediaCodec, index: Int, info: MediaCodec.BufferInfo
            ) {
                val render = (info.flags and MediaCodec.BUFFER_FLAG_END_OF_STREAM) == 0
                codec.releaseOutputBuffer(index, render)
            }

            override fun onError(codec: MediaCodec, e: MediaCodec.CodecException) {
                Log.e(TAG, "Codec error: ${e.message}, recoverable=${e.isRecoverable}")
                if (!e.isRecoverable) reinitialize()
            }

            override fun onOutputFormatChanged(codec: MediaCodec, format: MediaFormat) {
                Log.i(TAG, "Output format: $format")
            }
        })

        c.configure(format, surface, null, 0)
        c.start()
        codec = c
        Log.i(TAG, "H264Decoder initialized: ${width}x${height}")
    }

    private fun reinitialize() {
        Log.w(TAG, "Reinitializing decoder")
        try { codec?.stop(); codec?.release() } catch (_: Exception) {}
        codec = null
        inputBufferQueue.clear()
        initialize()
    }

    fun queueFrame(data: ByteArray, timestampUs: Long) {
        val c = codec ?: return
        val submitTime = System.currentTimeMillis()

        try {
            val index = inputBufferQueue.poll(BUFFER_WAIT_MS, TimeUnit.MILLISECONDS)
            if (index == null) {
                Log.d(TAG, "No input buffer within ${BUFFER_WAIT_MS}ms, dropping frame")
                return
            }

            val buf = c.getInputBuffer(index) ?: return
            buf.clear()
            if (data.size > buf.capacity()) {
                Log.w(TAG, "Frame too large: ${data.size} > ${buf.capacity()}")
                c.queueInputBuffer(index, 0, 0, timestampUs, 0)
                return
            }

            buf.put(data)
            c.queueInputBuffer(index, 0, data.size, timestampUs, 0)
            onDecodeLatency(System.currentTimeMillis() - submitTime)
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
        inputBufferQueue.clear()
    }
}
