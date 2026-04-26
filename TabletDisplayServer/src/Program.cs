using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using TabletDisplayServer.Capture;
using TabletDisplayServer.Config;
using TabletDisplayServer.Encoding;
using TabletDisplayServer.Input;
using TabletDisplayServer.Network;

var config = LoadConfig();
var cts = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    Console.WriteLine("[Server] Shutting down...");
    cts.Cancel();
};

Console.WriteLine("[Server] TabletDisplayServer starting");
Console.WriteLine($"[Server] Monitor: {config.TargetMonitorIndex}, Stream: {config.StreamResolution.Width}x{config.StreamResolution.Height} @ {config.TargetFps}fps");
Console.WriteLine($"[Server] Encoder preference: {config.EncoderPreference}, Bitrate: {config.TargetBitrateKbps}kbps");

IEncoder encoder = SelectEncoder(config);
var capture = new DxgiCapture(config.TargetMonitorIndex);
capture.Initialize();

var udpStreamer = new UdpStreamer(config.ListenPort);
var touchSimulator = new TouchInputSimulator();
var tcpControl = new TcpControlChannel(config, udpStreamer, touchSimulator);
tcpControl.Start();

_ = tcpControl.AcceptLoopAsync(cts.Token);

await RunCaptureLoopAsync(capture, encoder, udpStreamer, config, cts.Token);

encoder.Dispose();
capture.Dispose();
udpStreamer.Dispose();
tcpControl.Dispose();

static ServerConfig LoadConfig()
{
    var configuration = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
        .Build();

    var cfg = new ServerConfig();
    configuration.Bind(cfg);

    // Support snake_case keys directly
    if (int.TryParse(configuration["target_monitor_index"], out int mi)) cfg.TargetMonitorIndex = mi;
    if (int.TryParse(configuration["target_fps"], out int fps)) cfg.TargetFps = fps;
    if (int.TryParse(configuration["target_bitrate_kbps"], out int br)) cfg.TargetBitrateKbps = br;
    if (int.TryParse(configuration["listen_port"], out int port)) cfg.ListenPort = port;
    if (!string.IsNullOrEmpty(configuration["encoder_preference"])) cfg.EncoderPreference = configuration["encoder_preference"]!;

    var widthStr = configuration["stream_resolution:width"];
    var heightStr = configuration["stream_resolution:height"];
    if (int.TryParse(widthStr, out int w)) cfg.StreamResolution.Width = w;
    if (int.TryParse(heightStr, out int h)) cfg.StreamResolution.Height = h;

    return cfg;
}

static IEncoder SelectEncoder(ServerConfig config)
{
    var preference = config.EncoderPreference.ToLowerInvariant();
    var candidates = preference switch
    {
        "nvenc" => new IEncoder[] { new NvencEncoder() },
        "quicksync" => new IEncoder[] { new QuickSyncEncoder() },
        "software" => new IEncoder[] { new SoftwareEncoder() },
        _ => new IEncoder[] { new NvencEncoder(), new QuickSyncEncoder(), new SoftwareEncoder() }
    };

    foreach (var encoder in candidates)
    {
        Console.WriteLine($"[Server] Trying encoder: {encoder.Name}");
        if (encoder.TryInitialize(config.StreamResolution.Width, config.StreamResolution.Height,
                config.TargetFps, config.TargetBitrateKbps))
        {
            Console.WriteLine($"[Server] Using encoder: {encoder.Name}");
            foreach (var other in candidates.Where(e => e != encoder)) other.Dispose();
            return encoder;
        }
        encoder.Dispose();
    }

    throw new InvalidOperationException("[Server] No encoder available. Install FFmpeg libraries or ensure GPU encoders are accessible.");
}

static async Task RunCaptureLoopAsync(DxgiCapture capture, IEncoder encoder,
    UdpStreamer udpStreamer, ServerConfig config, CancellationToken ct)
{
    var frameInterval = TimeSpan.FromSeconds(1.0 / config.TargetFps);
    var statsInterval = TimeSpan.FromSeconds(5);
    var sw = Stopwatch.StartNew();
    var statsSw = Stopwatch.StartNew();

    int frameCount = 0;
    int droppedFrames = 0;
    long totalEncodeMs = 0;
    long totalSendMs = 0;
    uint frameId = 0;

    Console.WriteLine("[Server] Capture loop started");

    while (!ct.IsCancellationRequested)
    {
        var frameStart = sw.Elapsed;

        try
        {
            var captureStart = sw.Elapsed;
            byte[]? rawFrame = capture.CaptureFrame(config.StreamResolution.Width, config.StreamResolution.Height);

            if (rawFrame == null)
            {
                await Task.Delay(1, ct);
                continue;
            }

            if (!udpStreamer.HasClient)
            {
                var elapsed = sw.Elapsed - frameStart;
                var sleepTime = frameInterval - elapsed;
                if (sleepTime > TimeSpan.Zero) await Task.Delay(sleepTime, ct);
                continue;
            }

            var encodeStart = sw.Elapsed;
            bool forceKeyframe = frameId % 60 == 0;
            byte[]? encoded = encoder.EncodeFrame(rawFrame, config.StreamResolution.Width,
                config.StreamResolution.Height, forceKeyframe);
            var encodeMs = (long)(sw.Elapsed - encodeStart).TotalMilliseconds;
            totalEncodeMs += encodeMs;

            if (encoded == null)
            {
                droppedFrames++;
                continue;
            }

            var sendStart = sw.Elapsed;
            await udpStreamer.SendFrameAsync(encoded, ct);
            var sendMs = (long)(sw.Elapsed - sendStart).TotalMilliseconds;
            totalSendMs += sendMs;

            frameCount++;
            frameId++;

            if (statsSw.Elapsed >= statsInterval)
            {
                double fps = frameCount / statsSw.Elapsed.TotalSeconds;
                long avgEncode = frameCount > 0 ? totalEncodeMs / frameCount : 0;
                long avgSend = frameCount > 0 ? totalSendMs / frameCount : 0;
                Console.WriteLine($"[Server] FPS: {fps:F1}, EncodeMs: {avgEncode}, SendMs: {avgSend}, Dropped: {droppedFrames}, Clients: 1");
                frameCount = 0;
                droppedFrames = 0;
                totalEncodeMs = 0;
                totalSendMs = 0;
                statsSw.Restart();
            }
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex)
        {
            Console.WriteLine($"[Server] Capture loop error: {ex.Message}");
            await Task.Delay(100, ct);
        }

        var frameElapsed = sw.Elapsed - frameStart;
        var sleep = frameInterval - frameElapsed;
        if (sleep > TimeSpan.Zero)
            await Task.Delay(sleep, ct);
    }

    Console.WriteLine("[Server] Capture loop stopped");
}
