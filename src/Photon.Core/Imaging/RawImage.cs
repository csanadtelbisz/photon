namespace Photon.Core.Imaging;

public sealed record RawImage(byte[] Rgba, int Width, int Height, int SourceWidth, int SourceHeight);
