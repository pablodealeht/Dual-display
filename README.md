# TabletDisplay - Android Tablet as Second Monitor

Streams a Windows monitor to an Android tablet over USB via ADB port forwarding.
Latency target: under 30ms on a local USB connection.

---

## Architecture

```
Windows PC                         Android Tablet
-----------                        --------------
DxgiCapture -> Encoder -> UdpStreamer  --UDP--> UdpReceiver -> H264Decoder -> SurfaceView
                       TcpControlChannel <-TCP-> TcpControlChannel
                                                 TouchSender ------^
```

All traffic runs over USB using ADB TCP forwarding (no WiFi required).

---

## Prerequisites

### Windows (Server)
- Windows 10 or 11 (64-bit)
- .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8
- FFmpeg shared libraries for Windows (x64): https://github.com/BtbN/FFmpeg-Builds/releases
  - Download `ffmpeg-master-latest-win64-gpl-shared.zip`
  - Extract and copy the DLLs from `bin/` into the server output directory
- ADB (Android Debug Bridge): included in Android SDK Platform Tools
  - Download: https://developer.android.com/studio/releases/platform-tools

### Android Tablet (Client)
- Android 8.0 (API 26) or higher
- USB debugging enabled:
  1. Settings > About tablet > tap "Build number" 7 times
  2. Settings > Developer options > USB debugging: ON
- USB cable connected to the Windows PC

---

## Step-by-Step Setup

### 1. Build and run the Windows server

```bat
cd TabletDisplayServer
dotnet build -c Release
dotnet run -c Release
```

The server will print:
```
[Server] TabletDisplayServer starting
[Server] Monitor: 0, Stream: 1280x720 @ 60fps
[TcpControl] Listening on 127.0.0.1:5001
[UdpStreamer] Listening on 127.0.0.1:5000
```

### 2. Configure the server (optional)

Edit `TabletDisplayServer/appsettings.json`:

```json
{
  "target_monitor_index": 0,
  "stream_resolution": { "width": 1280, "height": 720 },
  "target_fps": 60,
  "target_bitrate_kbps": 10000,
  "listen_port": 5000,
  "encoder_preference": "auto"
}
```

- `target_monitor_index`: 0 = primary, 1 = secondary, etc.
- `encoder_preference`: `auto`, `nvenc`, `quicksync`, or `software`

### 3. Set up ADB port forwarding

Connect the tablet via USB, then run:

```bat
adb devices
```

You should see your tablet listed. Then forward the ports:

```bat
adb forward tcp:5000 tcp:5000
adb forward tcp:5001 tcp:5001
```

Verify the forwarding:
```bat
adb forward --list
```

### 4. Build and install the Android APK

```bat
cd TabletDisplayClient
gradlew assembleDebug
adb install app\build\outputs\apk\debug\app-debug.apk
```

Or open in Android Studio and run directly.

### 5. Connect

1. Launch **TabletDisplay** on the tablet
2. Leave the IP field as `127.0.0.1` (ADB forwarding routes it to your PC)
3. Tap **Connect via ADB**
4. The monitor stream should appear within 2-3 seconds

---

## How ADB Forwarding Works

```
Tablet app -> 127.0.0.1:5000/5001 (on tablet)
    -> USB cable ->
  127.0.0.1:5000/5001 (on PC, where the server listens)
```

The `adb forward` command makes the tablet's localhost ports map to the PC's
localhost ports through the USB cable. No WiFi, no firewall rules needed.

---

## Troubleshooting

**"No devices found" when running adb**
- Ensure USB debugging is enabled on the tablet
- Try a different USB cable or port
- Run `adb kill-server && adb start-server`

**"adb forward" fails**
- The tablet must be authorized: check for a popup on the tablet asking to
  allow USB debugging from this computer

**Server fails to start with "Monitor index N not found"**
- Change `target_monitor_index` in appsettings.json to 0

**Server logs "No encoder available"**
- FFmpeg DLLs are missing from the output directory
- Copy avcodec-*.dll, avutil-*.dll, swscale-*.dll, swresample-*.dll from
  the FFmpeg bin/ folder into the server output directory

**Black screen on tablet**
- Confirm ADB forwarding is active: `adb forward --list`
- Check the server console for "[UdpStreamer] Client set" message
- Try toggling the Stats overlay to confirm packets are arriving

**High latency (>100ms)**
- Switch encoder to `nvenc` or `quicksync` in appsettings.json
- Lower `stream_resolution` to 1280x720 or 960x540
- Ensure no other process is competing for the USB bandwidth

**App crashes on connect**
- Check logcat: `adb logcat -s TabletDisplay MainActivity H264Decoder`
- Ensure the tablet supports H.264 hardware decoding (all Android 4.1+ devices do)

---

## Stopping

- Server: press Ctrl+C in the console
- ADB forwarding: `adb forward --remove-all`
- Tablet: tap Disconnect button or close the app
