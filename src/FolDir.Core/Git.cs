namespace FolDir.Core;

/// <param name="Root">リポジトリの一番上のフォルダー。</param>
/// <param name="Directory">HEAD のあるフォルダー。ふつうは .git。</param>
/// <param name="Name">ブランチ名。ブランチの上にいないときはコミットの先頭 7 文字。</param>
public sealed record GitBranch(string Root, string Directory, string Name, bool IsDetached);

/// <summary>Git の今のブランチ。HEAD を直接読むため、git コマンドは要らない。</summary>
public static class Git
{
    /// <summary>そのフォルダーを含むリポジトリを、上へたどって探す。</summary>
    public static GitBranch? Find(string folder)
    {
        for (string? path = folder; !string.IsNullOrEmpty(path); path = Path.GetDirectoryName(path))
        {
            if (At(path) is { } found) return found;
        }
        return null;
    }

    /// <summary>そのフォルダー自身がリポジトリの一番上であれば返す。</summary>
    public static GitBranch? At(string folder)
    {
        try
        {
            string git = Path.Join(folder, ".git");
            if (!Directory.Exists(git))
            {
                if (!File.Exists(git)) return null;
                // ワークツリーとサブモジュールでは、.git は本当の場所を書いたファイル。
                const string prefix = "gitdir:";
                string link = File.ReadAllText(git).Trim();
                if (!link.StartsWith(prefix, StringComparison.Ordinal)) return null;
                git = Path.GetFullPath(link[prefix.Length..].Trim(), Path.GetFullPath(folder));
            }

            const string branch = "ref: refs/heads/";
            string head = File.ReadAllText(Path.Join(git, "HEAD")).Trim();
            if (head.StartsWith(branch, StringComparison.Ordinal))
            {
                // reftable 形式のリポジトリは、HEAD に本当の名前を書かない。
                string name = head[branch.Length..];
                return name == ".invalid" ? null : new GitBranch(folder, git, name, false);
            }
            return head.Length >= 40 && head.All(char.IsAsciiHexDigit) ? new GitBranch(folder, git, head[..7], true) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
