using ExploreMac.Core;

namespace ExploreMac.App.Services;

/// <summary>フォルダの中のフォルダ。サイドバーのツリー、パンくずの矢印、パスの候補で使う。</summary>
internal static class Subfolders
{
    /// <summary>名前順に返す。読めないフォルダは空として扱う。</summary>
    public static Task<List<(string Name, string Path)>> Of(string folder)
    {
        var hidden = Settings.Data.ShowHidden;
        return Task.Run(() =>
        {
            try
            {
                return ItemSorter.Sort(FolderLoader.Load(folder).FindAll(i => i.IsBrowsable && (hidden || !i.IsHidden)), new SortOrder(SortKey.Name, true))
                    .Select(i => (i.DisplayName, i.Path)).ToList();
            }
            catch (ReadException) { return []; }
        });
    }
}
