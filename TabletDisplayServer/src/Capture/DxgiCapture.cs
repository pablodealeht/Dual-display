using SharpDX;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;
using MapFlags = SharpDX.Direct3D11.MapFlags;

namespace TabletDisplayServer.Capture;

public sealed class DxgiCapture : IDisposable
{
    private readonly int _monitorIndex;
    private Device? _device;
    private OutputDuplication? _duplication;
    private Texture2D? _stagingTexture;
    private int _captureWidth;
    private int _captureHeight;
    private bool _initialized;

    public int CaptureWidth => _captureWidth;
    public int CaptureHeight => _captureHeight;

    public DxgiCapture(int monitorIndex)
    {
        _monitorIndex = monitorIndex;
    }

    public void Initialize()
    {
        using var factory = new Factory1();

        int adapterIndex = 0;
        Adapter1? targetAdapter = null;
        Output? targetOutput = null;

        int outputCount = 0;
        foreach (var adapter in factory.Adapters1)
        {
            foreach (var output in adapter.Outputs)
            {
                if (outputCount == _monitorIndex)
                {
                    targetAdapter = adapter;
                    targetOutput = output;
                    break;
                }
                output.Dispose();
                outputCount++;
            }
            if (targetOutput != null) break;
            adapter.Dispose();
            adapterIndex++;
        }

        if (targetAdapter == null || targetOutput == null)
            throw new InvalidOperationException($"Monitor index {_monitorIndex} not found. Available monitors: {outputCount}");

        _device = new Device(targetAdapter, DeviceCreationFlags.None);

        using var output1 = targetOutput.QueryInterface<Output1>();
        _duplication = output1.DuplicateOutput(_device);

        var desc = output1.Description;
        _captureWidth = desc.DesktopBounds.Right - desc.DesktopBounds.Left;
        _captureHeight = desc.DesktopBounds.Bottom - desc.DesktopBounds.Top;

        var texDesc = new Texture2DDescription
        {
            CpuAccessFlags = CpuAccessFlags.Read,
            BindFlags = BindFlags.None,
            Format = Format.B8G8R8A8_UNorm,
            Width = _captureWidth,
            Height = _captureHeight,
            MipLevels = 1,
            ArraySize = 1,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
        };
        _stagingTexture = new Texture2D(_device, texDesc);

        targetOutput.Dispose();
        targetAdapter.Dispose();

        _initialized = true;
        Console.WriteLine($"[DxgiCapture] Initialized monitor {_monitorIndex}: {_captureWidth}x{_captureHeight}");
    }

    public byte[]? CaptureFrame(int targetWidth, int targetHeight)
    {
        if (!_initialized || _duplication == null || _device == null || _stagingTexture == null)
            throw new InvalidOperationException("DxgiCapture not initialized");

        SharpDX.DXGI.Resource? screenResource = null;
        OutputDuplicateFrameInformation frameInfo;

        try
        {
            var result = _duplication.TryAcquireNextFrame(16, out frameInfo, out screenResource);
            if (result.Failure || screenResource == null)
                return null;

            using var screenTexture = screenResource.QueryInterface<Texture2D>();
            _device.ImmediateContext.CopyResource(screenTexture, _stagingTexture);
            _duplication.ReleaseFrame();

            var mapData = _device.ImmediateContext.MapSubresource(
                _stagingTexture, 0, MapMode.Read, MapFlags.None);

            byte[] rawData = new byte[_captureWidth * _captureHeight * 4];
            for (int row = 0; row < _captureHeight; row++)
            {
                System.Runtime.InteropServices.Marshal.Copy(
                    mapData.DataPointer + row * mapData.RowPitch,
                    rawData,
                    row * _captureWidth * 4,
                    _captureWidth * 4);
            }

            _device.ImmediateContext.UnmapSubresource(_stagingTexture, 0);

            if (targetWidth == _captureWidth && targetHeight == _captureHeight)
                return rawData;

            return ScaleFrame(rawData, _captureWidth, _captureHeight, targetWidth, targetHeight);
        }
        catch (SharpDXException ex) when (ex.ResultCode == ResultCode.AccessLost)
        {
            Console.WriteLine("[DxgiCapture] Access lost, reinitializing duplication...");
            ReinitializeDuplication();
            return null;
        }
        finally
        {
            screenResource?.Dispose();
        }
    }

    private void ReinitializeDuplication()
    {
        _duplication?.Dispose();
        _duplication = null;

        try
        {
            using var factory = new Factory1();
            var adapter = factory.Adapters1[0];
            using var output = adapter.Outputs[_monitorIndex];
            using var output1 = output.QueryInterface<Output1>();
            _duplication = output1.DuplicateOutput(_device!);
            Console.WriteLine("[DxgiCapture] Duplication reinitialized");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[DxgiCapture] Reinitialization failed: {ex.Message}");
        }
    }

    private static byte[] ScaleFrame(byte[] src, int srcW, int srcH, int dstW, int dstH)
    {
        byte[] dst = new byte[dstW * dstH * 4];
        float scaleX = (float)srcW / dstW;
        float scaleY = (float)srcH / dstH;

        for (int y = 0; y < dstH; y++)
        {
            int srcY = (int)(y * scaleY);
            if (srcY >= srcH) srcY = srcH - 1;

            for (int x = 0; x < dstW; x++)
            {
                int srcX = (int)(x * scaleX);
                if (srcX >= srcW) srcX = srcW - 1;

                int srcOffset = (srcY * srcW + srcX) * 4;
                int dstOffset = (y * dstW + x) * 4;

                dst[dstOffset] = src[srcOffset];
                dst[dstOffset + 1] = src[srcOffset + 1];
                dst[dstOffset + 2] = src[srcOffset + 2];
                dst[dstOffset + 3] = src[srcOffset + 3];
            }
        }

        return dst;
    }

    public void Dispose()
    {
        _duplication?.Dispose();
        _stagingTexture?.Dispose();
        _device?.Dispose();
    }
}
