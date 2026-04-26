package com.tabletdisplay

import android.os.Bundle
import android.util.Log
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.View
import android.view.WindowManager
import androidx.appcompat.app.AppCompatActivity
import com.tabletdisplay.databinding.ActivityMainBinding
import com.tabletdisplay.decoder.H264Decoder
import com.tabletdisplay.input.TouchSender
import com.tabletdisplay.network.StreamConfig
import com.tabletdisplay.network.TcpControlChannel
import com.tabletdisplay.network.UdpReceiver
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

private const val TAG = "MainActivity"
private const val DEFAULT_IP = "127.0.0.1"
private const val DEFAULT_TCP_PORT = 5001
private const val DEFAULT_UDP_PORT = 5000
private const val INITIAL_RECONNECT_DELAY_MS = 1_000L
private const val MAX_RECONNECT_DELAY_MS = 30_000L

class MainActivity : AppCompatActivity() {

    private lateinit var binding: ActivityMainBinding
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)

    private var tcpChannel: TcpControlChannel? = null
    private var udpReceiver: UdpReceiver? = null
    private var decoder: H264Decoder? = null
    private var touchSender: TouchSender? = null
    private var connectJob: Job? = null
    private var latencyOverlayVisible = false
    private var streamConfig: StreamConfig? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        hideSystemUi()

        binding.connectButton.setOnClickListener { startConnection() }
        binding.settingsButton.setOnClickListener { disconnect() }
        binding.latencyToggleButton.setOnClickListener { toggleLatencyOverlay() }

        binding.surfaceView.holder.addCallback(object : SurfaceHolder.Callback {
            override fun surfaceCreated(holder: SurfaceHolder) {}
            override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {}
            override fun surfaceDestroyed(holder: SurfaceHolder) { disconnect() }
        })

        binding.surfaceView.setOnTouchListener { view, event ->
            touchSender?.onTouchEvent(event, view.width, view.height) ?: false
        }
    }

    private fun startConnection() {
        val ip = binding.ipInput.text.toString().trim().ifEmpty { DEFAULT_IP }
        connectJob?.cancel()
        connectJob = scope.launch { connectWithRetry(ip) }
    }

    private suspend fun connectWithRetry(host: String) {
        var delay = INITIAL_RECONNECT_DELAY_MS
        var attempt = 0

        while (true) {
            attempt++
            updateStatus("Connecting to $host (attempt $attempt)...")
            try {
                connectOnce(host)
                delay = INITIAL_RECONNECT_DELAY_MS
            } catch (e: Exception) {
                Log.e(TAG, "Connection failed: ${e.message}")
                updateStatus("Disconnected. Retrying in ${delay / 1000}s...")
                showConnectionPanel()
                delay(delay)
                delay = minOf(delay * 2, MAX_RECONNECT_DELAY_MS)
            }
        }
    }

    private suspend fun connectOnce(host: String) {
        val tcp = TcpControlChannel(host, DEFAULT_TCP_PORT)
        tcpChannel = tcp

        val config = tcp.connect()
        streamConfig = config
        Log.i(TAG, "Connected: ${config.width}x${config.height} @ ${config.fps}fps")

        withContext(Dispatchers.Main) {
            showStreamView()
            updateStatus("Connected")
        }

        val surface = binding.surfaceView.holder.surface
        val dec = H264Decoder(surface, config.width, config.height) { latencyMs ->
            runOnUiThread {
                if (latencyOverlayVisible) {
                    binding.latencyOverlay.text = "Latency: ${latencyMs}ms"
                }
            }
        }
        dec.initialize()
        decoder = dec

        touchSender = TouchSender(tcp, config.width, config.height)

        var frameTimestamp = 0L
        val udp = UdpReceiver(DEFAULT_UDP_PORT) { frameData ->
            frameTimestamp += 1_000_000L / config.fps
            dec.queueFrame(frameData, frameTimestamp)
        }
        udpReceiver = udp

        try {
            udp.receiveLoop(config.fps)
        } finally {
            cleanupSession()
            throw Exception("UDP loop ended")
        }
    }

    private fun cleanupSession() {
        decoder?.release()
        decoder = null
        tcpChannel?.close()
        tcpChannel = null
        udpReceiver?.close()
        udpReceiver = null
        touchSender = null
    }

    private fun disconnect() {
        connectJob?.cancel()
        connectJob = null
        cleanupSession()
        scope.launch(Dispatchers.Main) { showConnectionPanel() }
    }

    private fun showStreamView() {
        binding.connectionPanel.visibility = View.GONE
        binding.surfaceView.visibility = View.VISIBLE
        binding.settingsButton.visibility = View.VISIBLE
        binding.latencyToggleButton.visibility = View.VISIBLE
    }

    private fun showConnectionPanel() {
        binding.surfaceView.visibility = View.GONE
        binding.settingsButton.visibility = View.GONE
        binding.latencyToggleButton.visibility = View.GONE
        binding.latencyOverlay.visibility = View.GONE
        binding.connectionPanel.visibility = View.VISIBLE
        latencyOverlayVisible = false
    }

    private fun toggleLatencyOverlay() {
        latencyOverlayVisible = !latencyOverlayVisible
        binding.latencyOverlay.visibility = if (latencyOverlayVisible) View.VISIBLE else View.GONE
    }

    private fun updateStatus(msg: String) {
        runOnUiThread { binding.statusText.text = msg }
    }

    private fun hideSystemUi() {
        window.decorView.systemUiVisibility = (
            View.SYSTEM_UI_FLAG_FULLSCREEN or
            View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or
            View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
        )
    }

    override fun onDestroy() {
        super.onDestroy()
        disconnect()
        scope.cancel()
    }
}
