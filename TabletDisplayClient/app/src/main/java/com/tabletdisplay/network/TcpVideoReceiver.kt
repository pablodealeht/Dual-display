package com.tabletdisplay.network

import android.util.Log
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.isActive
import kotlinx.coroutines.withContext
import java.io.DataInputStream
import java.net.Socket

private const val TAG = "TcpVideoReceiver"
private const val MAX_FRAME_BYTES = 4 * 1024 * 1024

class TcpVideoReceiver(
    private val host: String,
    private val port: Int,
    private val onFrameReady: (ByteArray) -> Unit
) {
    private var socket: Socket? = null

    suspend fun receiveLoop() = withContext(Dispatchers.IO) {
        val s = Socket(host, port)
        s.tcpNoDelay = true
        s.receiveBufferSize = 1024 * 1024
        socket = s
        val input = DataInputStream(s.getInputStream())

        Log.i(TAG, "TCP video stream connected to $host:$port")

        while (isActive) {
            try {
                val length = input.readInt()
                if (length <= 0 || length > MAX_FRAME_BYTES) {
                    Log.e(TAG, "Invalid frame length: $length")
                    break
                }
                val data = ByteArray(length)
                input.readFully(data)
                onFrameReady(data)
            } catch (e: Exception) {
                if (!isActive) break
                Log.e(TAG, "Receive error: ${e.message}")
                break
            }
        }

        Log.i(TAG, "TCP video receive loop stopped")
    }

    fun close() {
        try { socket?.close() } catch (_: Exception) {}
        socket = null
    }
}
