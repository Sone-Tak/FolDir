using System.Text;


[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
[assembly: AssemblyFixture(typeof(ExploreMac.Core.Tests.FakeServicesFixture))]

namespace ExploreMac.Core.Tests;

/// <summary>ゴミ箱の代わりに、一時フォルダへ移す偽の実装。本物のゴミ箱には触れない。</summary>
public sealed class FakeServices : ISystemServices
{
    public string Trash { get; } = Directory.CreateTempSubdirectory("exploremac-trash-").FullName;
    /// <summary>ゴミ箱へ移した直後に呼ぶ。置き換えの途中の失敗を再現する。</summary>
    public Action<string>? AfterTrash { get; set; }

    public string MoveToTrash(string path)
    {
        var target = Path.Combine(Trash, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(path));
        if (Directory.Exists(path)) Directory.Move(path, target);
        else File.Move(path, target);
        AfterTrash?.Invoke(path);
        return target;
    }

    public string DisplayName(string path) => Path.GetFileName(path);
    public string KindLabel(string extension) => extension.Length == 0 ? "ファイル" : extension + " 書類";
    public bool IsPackageExtension(string extension) => extension == "app";
}

public sealed class FakeServicesFixture : IDisposable
{
    public static FakeServices Services { get; private set; } = null!;

    public FakeServicesFixture() => SystemServices.Current = Services = new FakeServices();

    public void Dispose() => Directory.Delete(Services.Trash, recursive: true);
}

public sealed class Sandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("exploremac-tests-").FullName;

    public string At(string name) => Root + "/" + name;

    public string File(string name, string text = "x")
    {
        var path = At(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    public string Dir(string name) => Directory.CreateDirectory(At(name)).FullName;

    public string? Text(string name) => System.IO.File.Exists(At(name)) ? System.IO.File.ReadAllText(At(name)) : null;

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { }
    }
}
