namespace FolDir.Mac.Core;

internal static class PathUtil
{
    private static string Trim(string path) => path.Length > 1 ? path.TrimEnd('/') : path;

    public static string Name(string path)
    {
        path = Trim(path);
        if (path == "/") return path;
        return path[(path.LastIndexOf('/') + 1)..];
    }

    public static string Parent(string path)
    {
        path = Trim(path);
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "." : slash == 0 ? "/" : path[..slash];
    }

    public static string Join(string directory, string name) =>
        directory.EndsWith('/') ? directory + name : directory + "/" + name;
}
