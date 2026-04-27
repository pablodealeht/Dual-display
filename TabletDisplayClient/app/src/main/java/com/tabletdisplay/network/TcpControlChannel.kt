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

data class MonitorInfo(val index: Int, val name: String, val width: Int, val height: Int)

data class StreamConfig(
    val width: Int,
    val height: Int,
    val fps: Int,
    val codec: String,
    val monitors: List<MonitorInfo> = emptyList(),
    val currentMonitor: Int = 0
)

class TcpControlChannel(
    private val host: String,
    private val port: Int
) {
    private var socket: Socket? = null
    private var output: DataOutputStream? = null

    suspend fun connect(screenWidth: Int, screenHeight: Int): StreamConfig = withContext(Dispatchers.IO) {
        val s = Socket(host, port)
        s.tcpNoDelay = true
        s.soTimeout = 10_000
        socket = s

        val input  = DataInputStream(s.getInputStream())
        output = DataOutputStream(s.getOutputStream())

        // Read server handshake
        val length   = input.readInt()
        val jsonBytes = ByteArray(length)
        input.readFully(jsonBytes)

        val json = JSONObject(String(jsonBytes))

        val monitors = mutableListOf<MonitorInfo>()
        if (json.has("monitors")) {
            val arr = json.getJSONArray("monitors")
            for (i in 0 until arr.length()) {
                val m = arr.getJSONObject(i)
                monitors += MonitorInfo(
                    index  = m.getInt("index"),
                    name   = m.getString("name"),
                    width  = m.getInt("width"),
                    height = m.getInt("height")
                )
            }
        }

        val config = StreamConfig(
            width          = json.getInt("width"),
            height         = json.getInt("height"),
            fps            = json.getInt("fps"),
            codec          = json.getString("codec"),
            monitors       = monitors,
            currentMonitor = json.optInt("current_monitor", 0)
        )
        Log.i(TAG, "Handshake: ${config.width}x${config.height} @ ${config.fps}fps, ${monitors.size} monitors")

        // Send device info
        val deviceInfo = JSONObject().apply {
            put("screen_width",  screenWidth)
            put("screen_height", screenHeight)
        }
        val deviceBytes = deviceInfo.toString().toByteArray(Charsets.UTF_8)
        val out = output!!
        out.writeInt(deviceBytes.size)
        out.write(deviceBytes)
        out.flush()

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

    fun sendSwitchMonitor(monitorIndex: Int) {
        val out = output ?: return
        try {
            val json  = JSONObject().apply { put("cmd", "switch_monitor"); put("index", monitorIndex) }
            val bytes = json.toString().toByteArray(Charsets.UTF_8)
            synchronized(out) {
                out.writeByte(0x10)
                out.writeInt(bytes.size)
                out.write(bytes)
                out.flush()
            }
        } catch (e: Exception) {
            Log.e(TAG, "Switch monitor send failed: ${e.message}")
        }
    }

    fun close() {
        try { socket?.close() } catch (e: Exception) { Log.e(TAG, "Close error: ${e.message}") }
        socket = null
        output = null
    }

    val isConnected: Boolean get() = socket?.isConnected == true && socket?.isClosed == false
}
