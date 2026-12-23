namespace ExploreMac.Core;

/// <param name="Root">リポジトリの一番上のフォルダ。</param>
/// <param name="Directory">HEAD のあるフォルダ。ふつうは .git。</param>
/// <param name="Name">ブランチ名。ブランチの上にいないときはコミットの先頭 7 文字。</param>
public sealed record GitBranch(string Root, string Directory, string Name, bool IsDetached);

/// <summary>Git の今のブランチ。HEAD を直接読むため、git コマンドは要らない。</summary>
public static class Git
{
    /// <summary>そのフォルダを含むリポジトリを、上へたどって探す。</summary>
    public static GitBranch? Find(string folder)
    {
        for (var path = folder; !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path))
            if (At(path) is { } found) return found;
        return null;
    }

    /// <summary>そのフォルダ自身がリポジトリの一番上であれば返す。</summary>
    public static GitBranch? At(string folder)
    {
        try
        {
            var git = Path.Combine(folder, ".git");
            if (File.Exists(git))
            {
                // ワークツリーとサブモジュールでは、.git は本当の場所を書いたファイル。
                var link = File.ReadAllText(git).Trim();
                if (!link.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
                git = Path.GetFullPath(Path.Combine(folder, link["gitdir:".Length..].Trim()));
            }
            else if (!Directory.Exists(git)) return null;

            var head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
            const string branch = "ref: refs/heads/";
            if (head.StartsWith(branch, StringComparison.Ordinal))
                // reftable 形式のリポジトリは HEAD に本当の名前を書かない。
                return head[branch.Length..] is var name and not ".invalid" ? new GitBranch(folder, git, name, false) : null;
            return head.Length >= 40 && head.All(char.IsAsciiHexDigit) ? new GitBranch(folder, git, head[..7], true) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
