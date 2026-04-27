package com.tabletdisplay.input

import android.util.Log
import android.view.MotionEvent
import com.tabletdisplay.network.TcpControlChannel
import java.util.concurrent.Executors

private const val TAG = "TouchSender"

class TouchSender(
    private val tcpChannel: TcpControlChannel,
    private val streamWidth: Int,
    private val streamHeight: Int
) {
    private val executor = Executors.newSingleThreadExecutor()

    fun onTouchEvent(event: MotionEvent, viewWidth: Int, viewHeight: Int): Boolean {
        val pointerIndex = event.actionIndex
        val rawX = event.getX(pointerIndex)
        val rawY = event.getY(pointerIndex)
        val pressure = event.getPressure(pointerIndex)

        val normX = (rawX / viewWidth).coerceIn(0f, 1f)
        val normY = (rawY / viewHeight).coerceIn(0f, 1f)

        val eventType: Byte = when (event.actionMasked) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> 0
            MotionEvent.ACTION_MOVE -> 1
            MotionEvent.ACTION_UP, MotionEvent.ACTION_POINTER_UP -> 2
            else -> return false
        }

        executor.execute {
            tcpChannel.sendTouchEvent(eventType, normX, normY, pressure)
        }
        return true
    }

    fun release() {
        executor.shutdown()
    }
}
