namespace FolDir.Mac.Platform;

/// <summary>乗算済みアルファの BGRA8888。余白なし、上の行から並ぶ。</summary>
public sealed record IconPixels(int Width, int Height, byte[] Bgra);
