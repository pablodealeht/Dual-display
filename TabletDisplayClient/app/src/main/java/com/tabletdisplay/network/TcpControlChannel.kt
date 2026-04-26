package com.tabletdisplay.network

import android.util.Log
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.DataInputStream
import java.io.DataOutputStream
import java.net.Socket
import java.net.SocketException

private const val TAG = "TcpControlChannel"

data class StreamConfig(
    val width: Int,
    val height: Int,
    val fps: Int,
    val codec: String
)

class TcpControlChannel(
    private val host: String,
    private val port: Int
) {
    private var socket: Socket? = null
    private var output: DataOutputStream? = null

    suspend fun connect(): StreamConfig = withContext(Dispatchers.IO) {
        val s = Socket(host, port)
        s.tcpNoDelay = true
        s.soTimeout = 10_000
        socket = s

        val input = DataInputStream(s.getInputStream())
        output = DataOutputStream(s.getOutputStream())

        val length = input.readInt()
        val jsonBytes = ByteArray(length)
        input.readFully(jsonBytes)

        val json = JSONObject(String(jsonBytes))
        val config = StreamConfig(
            width = json.getInt("width"),
            height = json.getInt("height"),
            fps = json.getInt("fps"),
            codec = json.getString("codec")
        )
        Log.i(TAG, "Handshake received: ${config.width}x${config.height} @ ${config.fps}fps codec=${config.codec}")
        s.soTimeout = 0
        config
    }

    fun sendTouchEvent(eventType: Byte, x: Float, y: Float, pressure: Float) {
        val out = output ?: return
        try {
            synchronized(out) {
                out.writeByte(eventType.toInt())
                out.writeFloat(x)
                out.writeFloat(y)
                out.writeFloat(pressure)
                out.flush()
            }
        } catch (e: SocketException) {
            Log.e(TAG, "Touch send failed: ${e.message}")
        }
    }

    fun close() {
        try {
            socket?.close()
        } catch (e: Exception) {
            Log.e(TAG, "Close error: ${e.message}")
        }
        socket = null
        output = null
    }

    val isConnected: Boolean get() = socket?.isConnected == true && socket?.isClosed == false
}
