package com.tabletdisplay

import android.os.Build
import android.os.Bundle
import android.util.Log
import android.view.LayoutInflater
import android.view.SurfaceHolder
import android.view.View
import android.view.WindowInsets
import android.view.WindowInsetsController
import android.view.WindowManager
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import com.tabletdisplay.databinding.ActivityMainBinding
import com.tabletdisplay.decoder.H264Decoder
import com.tabletdisplay.input.TouchSender
import com.tabletdisplay.network.StreamConfig
import com.tabletdisplay.network.TcpControlChannel
import com.tabletdisplay.network.TcpVideoReceiver
import com.tabletdisplay.network.discoverServer
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

private const val TAG = "MainActivity"
private const val USB_HOST = "127.0.0.1"
private const val DEFAULT_TCP_PORT = 5001
private const val DEFAULT_UDP_PORT = 5000

class MainActivity : AppCompatActivity() {

    private lateinit var binding: ActivityMainBinding
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main)

    private var tcpChannel: TcpControlChannel? = null
    private var videoReceiver: TcpVideoReceiver? = null
    private var decoder: H264Decoder? = null
    private var touchSender: TouchSender? = null
    private var connectJob: Job? = null
    private var latencyOverlayVisible = false
    private var currentMonitors: List<com.tabletdisplay.network.MonitorInfo> = emptyList()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        hideSystemUi()

        binding.wifiButton.setOnClickListener { startWifiConnection() }
        binding.usbButton.setOnClickListener  { startUsbConnection()  }
        binding.helpButton.setOnClickListener { showHelp() }
        binding.settingsButton.setOnClickListener { disconnect() }
        binding.monitorButton.setOnClickListener { showMonitorPicker() }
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

    private fun startWifiConnection() {
        connectJob?.cancel()
        connectJob = scope.launch {
            updateStatus("Buscando servidor en la red...")
            setButtonsEnabled(false)
            val server = discoverServer()
            if (server == null) {
                updateStatus("No se encontró el servidor. Asegurate de estar en la misma WiFi.")
                setButtonsEnabled(true)
                return@launch
            }
            connectWithRetry(server.ip, server.videoPort, server.controlPort)
        }
    }

    private fun startUsbConnection() {
        connectJob?.cancel()
        connectJob = scope.launch {
            setButtonsEnabled(false)
            connectWithRetry(USB_HOST, DEFAULT_UDP_PORT, DEFAULT_TCP_PORT)
        }
    }

    private suspend fun connectWithRetry(host: String, videoPort: Int, controlPort: Int) {
        var attempt = 0
        while (true) {
            attempt++
            updateStatus("Conectando a $host (intento $attempt)...")
            try {
                connectOnce(host, videoPort, controlPort)
                // if connectOnce returns normally, loop again
            } catch (e: Exception) {
                Log.e(TAG, "Connection failed: ${e.message}")
                updateStatus("Sin conexión. Reintentando...")
                kotlinx.coroutines.delay(2000)
            }
        }
    }

    private suspend fun connectOnce(host: String, videoPort: Int, controlPort: Int) {
        val tcp = TcpControlChannel(host, controlPort)
        tcpChannel = tcp

        val (sw, sh) = getScreenSize()
        val config = tcp.connect(sw, sh)
        currentMonitors = config.monitors
        Log.i(TAG, "Connected: ${config.width}x${config.height} @ ${config.fps}fps")

        withContext(Dispatchers.Main) {
            showStreamView()
            updateStatus("Conectado")
        }

        val surface = binding.surfaceView.holder.surface
        val dec = H264Decoder(surface, config.width, config.height) { latencyMs ->
            runOnUiThread {
                if (latencyOverlayVisible) binding.latencyOverlay.text = "Latency: ${latencyMs}ms"
            }
        }
        dec.initialize()
        decoder = dec

        touchSender = TouchSender(tcp, config.width, config.height)

        var frameTimestamp = 0L
        val video = TcpVideoReceiver(host, videoPort) { frameData ->
            frameTimestamp += 1_000_000L / config.fps
            dec.queueFrame(frameData, frameTimestamp)
        }
        videoReceiver = video

        try {
            video.receiveLoop()
        } finally {
            cleanupSession()
            throw Exception("Stream ended")
        }
    }

    private fun cleanupSession() {
        decoder?.release(); decoder = null
        tcpChannel?.close(); tcpChannel = null
        videoReceiver?.close(); videoReceiver = null
        touchSender?.release(); touchSender = null
    }

    private fun disconnect() {
        connectJob?.cancel(); connectJob = null
        cleanupSession()
        scope.launch(Dispatchers.Main) {
            showConnectionPanel()
            setButtonsEnabled(true)
        }
    }

    private fun showStreamView() {
        binding.connectionPanel.visibility = View.GONE
        binding.surfaceView.visibility = View.VISIBLE
        binding.settingsButton.visibility = View.VISIBLE
        binding.monitorButton.visibility = View.VISIBLE
        binding.latencyToggleButton.visibility = View.VISIBLE
    }

    private fun showConnectionPanel() {
        binding.surfaceView.visibility = View.INVISIBLE
        binding.settingsButton.visibility = View.GONE
        binding.monitorButton.visibility = View.GONE
        binding.latencyToggleButton.visibility = View.GONE
        binding.latencyOverlay.visibility = View.GONE
        binding.connectionPanel.visibility = View.VISIBLE
        latencyOverlayVisible = false
        currentMonitors = emptyList()
    }

    private fun showMonitorPicker() {
        val monitors = currentMonitors
        if (monitors.isEmpty()) return
        val labels = monitors.map { "${it.name}  ${it.width}×${it.height}" }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("Elegir monitor")
            .setItems(labels) { _, i ->
                val tcp = tcpChannel ?: return@setItems
                scope.launch(Dispatchers.IO) { tcp.sendSwitchMonitor(monitors[i].index) }
            }
            .show()
    }

    private fun setButtonsEnabled(enabled: Boolean) {
        binding.wifiButton.isEnabled = enabled
        binding.usbButton.isEnabled  = enabled
    }

    private fun showHelp() {
        val view = LayoutInflater.from(this).inflate(R.layout.dialog_help, null)
        AlertDialog.Builder(this)
            .setView(view)
            .setPositiveButton("Entendido", null)
            .show()
            .window?.setBackgroundDrawableResource(android.R.color.transparent)
    }

    private fun toggleLatencyOverlay() {
        latencyOverlayVisible = !latencyOverlayVisible
        binding.latencyOverlay.visibility = if (latencyOverlayVisible) View.VISIBLE else View.GONE
    }

    private fun updateStatus(msg: String) {
        runOnUiThread { binding.statusText.text = msg }
    }

    @Suppress("DEPRECATION")
    private fun getScreenSize(): Pair<Int, Int> {
        return if (android.os.Build.VERSION.SDK_INT >= android.os.Build.VERSION_CODES.R) {
            val b = windowManager.currentWindowMetrics.bounds
            Pair(b.width(), b.height())
        } else {
            val p = android.graphics.Point()
            windowManager.defaultDisplay.getRealSize(p)
            Pair(p.x, p.y)
        }
    }

    private fun hideSystemUi() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            window.insetsController?.let {
                it.hide(WindowInsets.Type.statusBars() or WindowInsets.Type.navigationBars())
                it.systemBarsBehavior = WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            }
        } else {
            @Suppress("DEPRECATION")
            window.decorView.systemUiVisibility = (
                View.SYSTEM_UI_FLAG_FULLSCREEN or
                View.SYSTEM_UI_FLAG_HIDE_NAVIGATION or
                View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
            )
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        disconnect()
        scope.cancel()
    }
}
