package com.tabletdisplay.network

import android.util.Log
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress

private const val TAG         = "WifiDiscovery"
private const val BEACON_PORT = 5002
private const val PROBE_MSG   = "TABLETDISPLAY_DISCOVER"

data class DiscoveredServer(val ip: String, val videoPort: Int, val controlPort: Int)

suspend fun discoverServer(): DiscoveredServer? = withContext(Dispatchers.IO) {
    // Strategy 1: send a probe to broadcast and wait for unicast reply (works when
    // Ethernet↔WiFi broadcasts are asymmetric, which is common on home routers).
    tryProbe() ?: tryListenForBeacon()
}

/** Send broadcast probe → wait for server unicast reply (5 s). */
private fun tryProbe(): DiscoveredServer? {
    try {
        DatagramSocket().use { socket ->
            socket.broadcast = true
            socket.soTimeout = 5_000

            val probe    = PROBE_MSG.toByteArray(Charsets.UTF_8)
            val bcast    = InetAddress.getByName("255.255.255.255")
            socket.send(DatagramPacket(probe, probe.size, bcast, BEACON_PORT))
            Log.d(TAG, "Probe sent to 255.255.255.255:$BEACON_PORT")

            val buf    = ByteArray(512)
            val packet = DatagramPacket(buf, buf.size)
            socket.receive(packet)

            return parsePayload(packet)
        }
    } catch (e: Exception) {
        Log.d(TAG, "Probe timeout/error: ${e.message}")
        return null
    }
}

/** Passively listen on the beacon port for a server broadcast (5 s). */
private fun tryListenForBeacon(): DiscoveredServer? {
    try {
        DatagramSocket(BEACON_PORT).use { socket ->
            socket.soTimeout = 5_000
            val buf    = ByteArray(512)
            val packet = DatagramPacket(buf, buf.size)
            socket.receive(packet)
            Log.d(TAG, "Beacon received from ${packet.address.hostAddress}")
            return parsePayload(packet)
        }
    } catch (e: Exception) {
        Log.d(TAG, "Beacon listen timeout/error: ${e.message}")
        return null
    }
}

private fun parsePayload(packet: DatagramPacket): DiscoveredServer? {
    return try {
        val json    = JSONObject(String(packet.data, 0, packet.length, Charsets.UTF_8))
        if (json.optString("service") != "TabletDisplay") return null
        DiscoveredServer(
            ip          = packet.address.hostAddress ?: return null,
            videoPort   = json.getInt("video_port"),
            controlPort = json.getInt("control_port")
        )
    } catch (e: Exception) { null }
}
