namespace FolDir.Mac.Core;

public sealed class ReadException : IOException
{
    public int Code { get; }
    public string Path { get; }
    public bool IsPermission => Code is LibSystem.EPERM or LibSystem.EACCES;

    internal ReadException(int code, string path) : base(LibSystem.Message(code))
    {
        Code = code;
        Path = path;
    }
}
