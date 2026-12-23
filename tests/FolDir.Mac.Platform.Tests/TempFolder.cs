namespace ExploreMac.Platform.Tests;

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("ExploreMac.Platform.Tests-").FullName;

    public string File(string name, string content = "内容")
    {
        var path = System.IO.Path.Combine(Path, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public string Folder(string name) => Directory.CreateDirectory(System.IO.Path.Combine(Path, name)).FullName;

    /// <summary>上半分が赤、下半分が青の画像。</summary>
    public string Image(string name, int width, int height)
    {
        var path = System.IO.Path.Combine(Path, name);
        using var writer = new BinaryWriter(System.IO.File.Create(path));
        var stride = (width * 3 + 3) / 4 * 4;
        writer.Write("BM"u8);
        writer.Write(54 + stride * height);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((short)1);
        writer.Write((short)24);
        writer.Write(new byte[24]);
        for (var y = 0; y < height; y++) // BMP は下の行から並ぶ
        {
            var row = new byte[stride];
            for (var x = 0; x < width; x++) row[x * 3 + (y < height / 2 ? 0 : 2)] = 255;
            writer.Write(row);
        }
        return path;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
