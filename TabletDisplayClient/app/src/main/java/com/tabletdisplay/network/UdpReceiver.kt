package com.tabletdisplay.network

import android.util.Log
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.isActive
import kotlinx.coroutines.withContext
import java.net.DatagramPacket
import java.net.DatagramSocket

private const val TAG = "UdpReceiver"
private const val MAX_PACKET_SIZE = 1500
private const val HEADER_SIZE = 10
private const val MAX_INCOMPLETE_FRAMES = 64

class UdpReceiver(
    private val port: Int,
    private val onFrameReady: (ByteArray) -> Unit
) {
    private var socket: DatagramSocket? = null

    // frameId -> (totalPackets, map of packetIndex -> data)
    private val partialFrames = LinkedHashMap<Long, PartialFrame>()
    private var lastCompletedFrameId = -1L
    private var lastFrameId = -1L

    private data class PartialFrame(
        val totalPackets: Int,
        val packets: MutableMap<Int, ByteArray> = mutableMapOf(),
        val receivedAt: Long = System.currentTimeMillis()
    ) {
        val isComplete: Boolean get() = packets.size == totalPackets
    }

    suspend fun receiveLoop(fps: Int) = withContext(Dispatchers.IO) {
        val s = DatagramSocket(port)
        socket = s
        val buf = ByteArray(MAX_PACKET_SIZE)
        val packet = DatagramPacket(buf, buf.size)
        val maxAgeMs = (3_000L / fps.coerceAtLeast(1))

        Log.i(TAG, "UDP receive loop started on port $port")

        while (isActive) {
            try {
                s.receive(packet)
                processPacket(buf, packet.length, maxAgeMs)
            } catch (e: Exception) {
                if (!isActive) break
                Log.e(TAG, "UDP receive error: ${e.message}")
                break
            }
        }
        Log.i(TAG, "UDP receive loop stopped")
    }

    private fun processPacket(buf: ByteArray, length: Int, maxAgeMs: Long) {
        if (length < HEADER_SIZE) {
            Log.w(TAG, "Packet too small: $length bytes")
            return
        }

        val frameId = readUint32(buf, 0)
        val packetIndex = readUint16(buf, 4)
        val totalPackets = readUint16(buf, 6)
        val dataLength = readUint16(buf, 8)

        if (HEADER_SIZE + dataLength > length) {
            Log.w(TAG, "Truncated packet: expected ${HEADER_SIZE + dataLength}, got $length")
            return
        }

        if (frameId <= lastCompletedFrameId && lastCompletedFrameId != -1L) return

        evictStaleFrames(maxAgeMs)

        val frame = partialFrames.getOrPut(frameId) { PartialFrame(totalPackets) }
        val payload = ByteArray(dataLength)
        System.arraycopy(buf, HEADER_SIZE, payload, 0, dataLength)
        frame.packets[packetIndex] = payload

        if (frame.isComplete) {
            val assembled = assembleFrame(frame)
            partialFrames.remove(frameId)
            lastCompletedFrameId = frameId
            onFrameReady(assembled)
        }

        lastFrameId = frameId.toLong()
    }

    private fun assembleFrame(frame: PartialFrame): ByteArray {
        val totalSize = frame.packets.values.sumOf { it.size }
        val result = ByteArray(totalSize)
        var offset = 0
        for (i in 0 until frame.totalPackets) {
            val chunk = frame.packets[i] ?: break
            chunk.copyInto(result, offset)
            offset += chunk.size
        }
        return result
    }

    private fun evictStaleFrames(maxAgeMs: Long) {
        val now = System.currentTimeMillis()
        val toRemove = partialFrames.entries
            .filter { now - it.value.receivedAt > maxAgeMs }
            .map { it.key }
        toRemove.forEach {
            partialFrames.remove(it)
            Log.d(TAG, "Evicted incomplete frame $it")
        }

        while (partialFrames.size > MAX_INCOMPLETE_FRAMES) {
            val oldest = partialFrames.keys.first()
            partialFrames.remove(oldest)
            Log.d(TAG, "Evicted oldest frame $oldest (buffer full)")
        }
    }

    fun close() {
        socket?.close()
        socket = null
    }

    private fun readUint32(buf: ByteArray, offset: Int): Long =
        ((buf[offset].toLong() and 0xFF) shl 24) or
        ((buf[offset + 1].toLong() and 0xFF) shl 16) or
        ((buf[offset + 2].toLong() and 0xFF) shl 8) or
        (buf[offset + 3].toLong() and 0xFF)

    private fun readUint16(buf: ByteArray, offset: Int): Int =
        ((buf[offset].toInt() and 0xFF) shl 8) or
        (buf[offset + 1].toInt() and 0xFF)
}
