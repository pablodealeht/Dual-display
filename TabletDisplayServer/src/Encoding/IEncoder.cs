namespace TabletDisplayServer.Encoding;

public interface IEncoder : IDisposable
{
    string Name { get; }
    bool TryInitialize(int width, int height, int fps, int bitrateKbps);
    byte[]? EncodeFrame(byte[] rgbaData, int width, int height, bool forceKeyframe);
}
