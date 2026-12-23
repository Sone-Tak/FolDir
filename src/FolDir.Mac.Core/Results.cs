namespace ExploreMac.Core;

public enum ConflictChoice { Replace, KeepBoth, Skip, Cancel }

public enum TransferMode { Copy, Move }

public readonly record struct OperationStep(string From, string To);

public sealed record OperationFailure(string Name, string Reason);

/// <summary>ディスク上で行ったことの記録。取り消しに使う。</summary>
public sealed class OperationResult
{
    public List<OperationStep> Steps { get; } = [];
    /// <summary>「置き換え」でゴミ箱に移した項目（元の場所 → ゴミ箱内の場所）。</summary>
    public List<OperationStep> Replaced { get; } = [];
    public List<OperationFailure> Failures { get; } = [];
    public bool Cancelled { get; set; }
}

public readonly record struct OperationProgress(
    long CompletedBytes, long TotalBytes, int CompletedItems, int TotalItems, string CurrentName);

public sealed class OperationException : IOException
{
    public string Name { get; }
    internal string Reason { get; }

    internal OperationException(string name, string reason, Exception? inner = null)
        : base($"「{name}」: {reason}", inner)
    {
        Name = name;
        Reason = reason;
    }
}
