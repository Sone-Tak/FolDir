using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using FolDir.Mac.Services;
using FolDir.Mac.Core;

namespace FolDir.Mac.Tests;

[Collection("ui")] // 画面は 1 つのスレッドで動くため、並行させない
public class WindowTests
{
    private const RawInputModifiers Cmd = RawInputModifiers.Meta, Shift = RawInputModifiers.Shift, Alt = RawInputModifiers.Alt;

    [Fact]
    public Task Double_click_enters_folder_and_history_restores_place() => UiHost.Run(async ui =>
    {
        ui.File("docs/a.txt");
        ui.File("b.txt");
        await ui.Open();
        Assert.Equal(["docs", "b.txt"], ui.Names);
        ui.Click(ui.At("docs"), count: 2);
        await ui.Until(() => ui.Names is ["a.txt"]);
        ui.Press(Key.Up, Alt);
        await ui.Until(() => ui.SelectedNames is ["docs"]);
        ui.Press(Key.Left, Alt);
        await ui.Until(() => ui.Names is ["a.txt"]);
        ui.Press(Key.Right, Alt);
        await ui.Until(() => ui.Names.Length == 2);
    });

    [Fact]
    public Task Toolbar_buttons_go_back_and_forward() => UiHost.Run(async ui =>
    {
        ui.File("docs/a.txt");
        await ui.Open();
        Button Tool(string name) => ui.Window.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);
        void Push(string name)
        {
            var button = Tool(name);
            ui.Click(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), ui.Window)!.Value);
        }
        ui.Click(ui.At("docs"), count: 2);
        await ui.Until(() => ui.Names is ["a.txt"]);
        Assert.False(Tool("進む").IsEnabled);
        Push("戻る");
        await ui.Until(() => ui.Names is ["docs"]);
        Push("進む");
        await ui.Until(() => ui.Names is ["a.txt"]);
    });

    [Fact]
    public Task Mouse_side_buttons_go_back_and_forward() => UiHost.Run(async ui =>
    {
        ui.File("docs/a.txt");
        await ui.Open();
        void Side(Point p, MouseButton button)
        {
            ui.Window.MouseDown(p, button);
            ui.Window.MouseUp(p, button);
        }
        var row = ui.At("docs");
        var header = ui.Window.Files.Canvas.TranslatePoint(new Point(40, -10), ui.Window)!.Value;
        ui.Click(row, count: 2);
        await ui.Until(() => ui.Names is ["a.txt"]);
        var order = ui.Window.ActiveTab.Order;
        Side(row, MouseButton.XButton1);
        await ui.Until(() => ui.Names is ["docs"]);
        Side(row, MouseButton.XButton2);
        await ui.Until(() => ui.Names is ["a.txt"]);
        // 見出しの上でも、並べ替えずに移動する。
        Side(header, MouseButton.XButton1);
        await ui.Until(() => ui.Names is ["docs"]);
        Assert.Equal(order, ui.Window.ActiveTab.Order);
    });

    [Fact]
    public Task Keyboard_and_click_selection() => UiHost.Run(async ui =>
    {
        for (var i = 1; i <= 12; i++) ui.File($"f{i}.txt");
        await ui.Open();
        ui.Click(ui.At("f2.txt"));
        ui.Press(Key.Down);
        Assert.Equal(["f3.txt"], ui.SelectedNames);
        ui.Press(Key.Down, Shift);
        ui.Press(Key.Down, Shift);
        ui.Press(Key.Up, Shift);
        Assert.Equal(["f3.txt", "f4.txt"], ui.SelectedNames);
        ui.Click(ui.At("f10.txt"), Cmd);
        Assert.Equal(3, ui.SelectedNames.Length);
        ui.Click(ui.At("f12.txt"), Shift);
        Assert.Equal(["f10.txt", "f11.txt", "f12.txt"], ui.SelectedNames);
        ui.Press(Key.A, Cmd);
        Assert.Equal(12, ui.SelectedNames.Length);
        ui.Press(Key.Escape);
        ui.Type("f7");
        Assert.Equal(["f7.txt"], ui.SelectedNames);
    });

    [Fact]
    public Task Marquee_selects_rows() => UiHost.Run(async ui =>
    {
        for (var i = 1; i <= 6; i++) ui.File($"f{i}.txt");
        await ui.Open();
        var from = ui.At("f2.txt") + new Point(500, 0);
        ui.Window.MouseDown(from, MouseButton.Left);
        ui.Window.MouseMove(ui.At("f3.txt") + new Point(480, 0), RawInputModifiers.LeftMouseButton);
        ui.Window.MouseMove(ui.At("f4.txt") + new Point(400, 0), RawInputModifiers.LeftMouseButton);
        ui.Window.MouseUp(ui.At("f4.txt") + new Point(400, 0), MouseButton.Left);
        Assert.Equal(["f2.txt", "f3.txt", "f4.txt"], ui.SelectedNames);
    });

    [Fact]
    public Task Rename_with_F2_keeps_extension_and_undo() => UiHost.Run(async ui =>
    {
        ui.File("old.txt", "body");
        ui.File("other.txt");
        await ui.Open();
        ui.Select("old.txt");
        ui.Press(Key.F2);
        Assert.True(ui.Window.Files.IsRenaming);
        ui.Type("新しい名前");
        ui.Press(Key.Enter);
        await ui.Until(() => ui.SelectedNames is ["新しい名前.txt"]);
        Assert.Equal("body", File.ReadAllText(Path.Combine(ui.Root, "新しい名前.txt")));
        ui.Press(Key.Z, Cmd);
        await ui.Until(() => ui.Names.Contains("old.txt"));
    });

    [Fact]
    public Task Rename_to_existing_name_is_refused() => UiHost.Run(async ui =>
    {
        ui.File("a.txt", "A");
        ui.File("b.txt", "B");
        await ui.Open();
        ui.Select("a.txt");
        ui.Press(Key.F2);
        ui.Type("b");
        ui.Press(Key.Enter);
        await ui.Until(() => ui.Window.Dialogs.IsOpen);
        ui.Press(Key.Escape);
        await ui.Until(() => !ui.Window.Dialogs.IsOpen);
        Assert.Equal("B", File.ReadAllText(Path.Combine(ui.Root, "b.txt")));
        Assert.Equal("A", File.ReadAllText(Path.Combine(ui.Root, "a.txt")));
    });

    [Fact]
    public Task New_folder_starts_renaming() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        await ui.Open();
        ui.Press(Key.N, Cmd | Shift);
        await ui.Until(() => ui.Window.Files.IsRenaming);
        ui.Type("資料");
        ui.Press(Key.Enter);
        await ui.Until(() => ui.SelectedNames is ["資料"]);
        Assert.True(Directory.Exists(Path.Combine(ui.Root, "資料")));
    });

    [Fact]
    public Task Cut_and_paste_moves_and_undo_restores() => UiHost.Run(async ui =>
    {
        ui.File("a.txt", "A");
        ui.Folder("dest");
        await ui.Open();
        ui.Select("a.txt");
        ui.Press(Key.X, Cmd);
        ui.Window.OpenPath(Path.Combine(ui.Root, "dest"));
        await ui.Until(() => ui.Window.ActiveTab is { IsLoading: false, Items.Count: 0 });
        ui.Press(Key.V, Cmd);
        await ui.Until(() => ui.SelectedNames is ["a.txt"]);
        Assert.False(File.Exists(Path.Combine(ui.Root, "a.txt")));
        ui.Press(Key.Z, Cmd);
        await ui.Until(() => File.Exists(Path.Combine(ui.Root, "a.txt")) && ui.Names.Length == 0);
    });

    [Fact]
    public Task Copy_conflict_asks_and_keeps_both() => UiHost.Run(async ui =>
    {
        ui.File("a.txt", "new");
        ui.File("dest/a.txt", "old");
        await ui.Open();
        ui.Select("a.txt");
        ui.Press(Key.C, Cmd);
        ui.Window.OpenPath(Path.Combine(ui.Root, "dest"));
        await ui.Until(() => ui.Names is ["a.txt"]);
        ui.Press(Key.V, Cmd);
        await ui.Until(() => ui.Window.Dialogs.IsOpen);
        ui.Window.Dialogs.GetVisualDescendants().OfType<Button>().First(b => b.Content is "両方残す").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ui.Until(() => ui.Names.Length == 2);
        Assert.Equal("old", File.ReadAllText(Path.Combine(ui.Root, "dest/a.txt")));
        Assert.Equal("new", File.ReadAllText(Path.Combine(ui.Root, "dest/a (2).txt")));
    });

    [Fact]
    public Task Delete_moves_to_trash_and_undo_restores() => UiHost.Run(async ui =>
    {
        ui.File("a.txt", "A");
        ui.File("b.txt");
        await ui.Open();
        ui.Select("a.txt");
        ui.Press(Key.Back, Cmd);
        await ui.Until(() => ui.Names is ["b.txt"]);
        Assert.Equal(["b.txt"], ui.SelectedNames);
        ui.Press(Key.Z, Cmd);
        await ui.Until(() => ui.Names.Length == 2);
    });

    [Fact]
    public Task Shortcuts_edit_text_while_typing() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        await ui.Open();
        ui.Select("a.txt");
        ui.Press(Key.F, Cmd);
        ui.Type("abc");
        ui.Press(Key.Back, Cmd);
        ui.Press(Key.Delete);
        await Task.Delay(50);
        Assert.True(File.Exists(Path.Combine(ui.Root, "a.txt")));
    });

    [Fact]
    public Task Search_finds_nested_items_and_clears() => UiHost.Run(async ui =>
    {
        ui.File("x/y/報告書.txt");
        ui.File("報告.md");
        ui.File("other.txt");
        await ui.Open();
        ui.Press(Key.F, Cmd);
        ui.Type("報告");
        await ui.Until(() => ui.Names.Length == 2 && !ui.Window.ActiveTab.IsSearching);
        ui.Press(Key.Escape);
        await ui.Until(() => ui.Names.Length == 3);
    });

    [Fact]
    public Task External_changes_appear_and_keep_selection() => UiHost.Run(async ui =>
    {
        ui.File("b.txt");
        await ui.Open();
        ui.Select("b.txt");
        await Task.Delay(300);
        ui.File("a.txt");
        await ui.Until(() => ui.Names is ["a.txt", "b.txt"]);
        Assert.Equal(["b.txt"], ui.SelectedNames);
        ui.File("c.txt");
        await ui.Until(() => ui.Names.Length == 3);
    });

    [Fact]
    public Task Sort_hidden_and_views() => UiHost.Run(async ui =>
    {
        ui.File("a.txt", "123");
        ui.File("b.txt", "1");
        ui.File(".hidden", "12");
        await ui.Open();
        ui.Window.ActiveTab.SetOrder(new SortOrder(SortKey.Size, false));
        Assert.Equal(["a.txt", "b.txt"], ui.Names);
        ui.Press(Key.OemPeriod, Cmd | Shift);
        Assert.Equal(["a.txt", ".hidden", "b.txt"], ui.Names);
        ui.Press(Key.OemPeriod, Cmd | Shift);
        ui.Press(Key.D2, Cmd);
        ui.Select("a.txt");
        ui.Click(ui.At("b.txt"));
        Assert.Equal(["b.txt"], ui.SelectedNames);
        ui.Press(Key.D1, Cmd);
        Assert.Equal(["b.txt"], ui.SelectedNames);
        ui.Window.ActiveTab.SetOrder(new SortOrder(SortKey.Name, true));
    });

    [Fact]
    public Task Tabs_are_independent() => UiHost.Run(async ui =>
    {
        ui.File("one/1.txt");
        ui.File("two/2.txt");
        await ui.Open(Path.Combine(ui.Root, "one"));
        ui.Window.AddTab(Path.Combine(ui.Root, "two"));
        await ui.Until(() => ui.Names is ["2.txt"]);
        ui.Press(Key.Tab, RawInputModifiers.Control);
        Assert.Equal(["1.txt"], ui.Names);
        ui.Press(Key.W, Cmd);
        Assert.Single(ui.Window.Tabs);
        Assert.Equal(["2.txt"], ui.Names);
    });

    [Fact]
    public Task Opening_from_outside_reuses_tab() => UiHost.Run(async ui =>
    {
        ui.File("sub/a.txt");
        await ui.Open();
        ui.Window.OpenFromOutside(ui.Root);
        Assert.Single(ui.Window.Tabs);
        ui.Window.OpenFromOutside(Path.Combine(ui.Root, "sub/a.txt"));
        await ui.Until(() => ui.SelectedNames is ["a.txt"]);
        Assert.Equal(2, ui.Window.Tabs.Count);
    });

    [Fact]
    public Task Address_bar_accepts_paths() => UiHost.Run(async ui =>
    {
        ui.File("sub/a.txt");
        await ui.Open();
        ui.Press(Key.L, Cmd);
        ui.Type(Path.Combine(ui.Root, "sub/a.txt"));
        ui.Press(Key.Enter);
        await ui.Until(() => ui.SelectedNames is ["a.txt"]);
        ui.Press(Key.L, Cmd);
        ui.Type("/no/such/place");
        ui.Press(Key.Enter);
        await ui.Until(() => ui.Window.Dialogs.IsOpen);
        ui.Press(Key.Escape);
    });

    [Fact]
    public Task Drop_moves_into_folder() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        ui.Folder("dest");
        await ui.Open();
        await ui.Window.Transfer([Path.Combine(ui.Root, "a.txt")], Path.Combine(ui.Root, "dest"), TransferMode.Move);
        await ui.Until(() => ui.Names is ["dest"]);
    });

    [Fact]
    public Task Context_menu_opens_on_item_and_blank() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        await ui.Open();
        foreach (var p in new[] { ui.At("a.txt"), ui.At("a.txt") + new Point(0, 200) })
        {
            ui.Window.MouseDown(p, MouseButton.Right);
            ui.Window.MouseUp(p, MouseButton.Right);
            await ui.Until(() => ui.Window.GetVisualDescendants().OfType<MenuItem>().Any(i => i.Header is "Finderに表示"));
            ui.Press(Key.Escape);
            await ui.Until(() => !ui.Window.GetVisualDescendants().OfType<MenuItem>().Any());
        }
    });

    private static MenuItem[] MenuItems(UiHost ui) => ui.Window.GetVisualDescendants().OfType<MenuItem>().ToArray();

    private static async Task OpenMenu(UiHost ui, Point at)
    {
        ui.Window.MouseDown(at, MouseButton.Right);
        ui.Window.MouseUp(at, MouseButton.Right);
        await ui.Until(() => MenuItems(ui).Length > 0);
    }

    private static async Task ClickMenu(UiHost ui, string header)
    {
        var item = MenuItems(ui).First(i => i.Header is string text && text == header);
        ui.Click(item.TranslatePoint(new Point(40, 14), ui.Window)!.Value);
        await ui.Until(() => MenuItems(ui).Length == 0);
    }

    [Fact]
    public Task Menu_duplicates_compresses_and_expands() => UiHost.Run(async ui =>
    {
        ui.File("a.txt", "body");
        await ui.Open();
        await OpenMenu(ui, ui.At("a.txt"));
        await ClickMenu(ui, "複製");
        await ui.Until(() => ui.SelectedNames is ["a - コピー.txt"]);
        await OpenMenu(ui, ui.At("a.txt"));
        await ClickMenu(ui, "圧縮");
        await ui.Until(() => ui.SelectedNames is ["a.txt.zip"]);
        await OpenMenu(ui, ui.At("a.txt.zip"));
        await ClickMenu(ui, "ここに展開");
        await ui.Until(() => ui.SelectedNames is ["a (2).txt"]);
        Assert.Equal("body", File.ReadAllText(Path.Combine(ui.Root, "a (2).txt")));
        ui.Press(Key.Z, Cmd);
        await ui.Until(() => ui.Names.Length == 3);
    });

    [Fact]
    public Task Menu_strip_starts_renaming_and_keeps_editor() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        await ui.Open();
        await OpenMenu(ui, ui.At("a.txt"));
        var rename = ui.Window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("quick") && Avalonia.Automation.AutomationProperties.GetName(b) == "名前の変更");
        ui.Click(rename.TranslatePoint(new Point(20, 20), ui.Window)!.Value);
        await ui.Until(() => ui.Window.Files.IsRenaming);
        Assert.Empty(MenuItems(ui));
        await Task.Delay(100);
        ui.Type("b");
        ui.Press(Key.Enter);
        await ui.Until(() => ui.SelectedNames is ["b.txt"]);
    });

    [Fact]
    public Task Menu_works_with_keyboard() => UiHost.Run(async ui =>
    {
        ui.File("sub/a.txt");
        await ui.Open();
        await OpenMenu(ui, ui.At("sub"));
        ui.Press(Key.Down);
        Assert.Equal("開く", MenuItems(ui).Single(i => i.IsSelected).Header);
        var row = MenuItems(ui).Single(i => i.IsSelected).GetVisualDescendants().OfType<Border>().First(b => b.Name == "MenuRow");
        Assert.NotEqual(Avalonia.Media.Brushes.Transparent, row.Background);
        ui.Press(Key.Enter);
        await ui.Until(() => ui.Names is ["a.txt"]);
    });

    [Fact]
    public Task Branch_is_shown_and_follows_checkout() => UiHost.Run(async ui =>
    {
        ui.File("repo/.git/HEAD", "ref: refs/heads/feature/検索\n");
        ui.File("repo/src/a.txt");
        ui.Folder("plain");
        await ui.Open();
        await ui.Until(() => ui.Window.ActiveTab.Branches.Count == 1);
        Assert.Null(ui.Window.ActiveTab.Branch);
        Assert.Equal("feature/検索", ui.Window.ActiveTab.Branches[Path.Combine(ui.Root, "repo")]);
        ui.Window.OpenPath(Path.Combine(ui.Root, "repo/src"));
        Button Chip() => ui.Window.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("branch"));
        await ui.Until(() => Chip().IsVisible);
        Assert.Contains(Chip().GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "feature/検索");
        await Task.Delay(300);
        ui.File("repo/.git/HEAD", "ref: refs/heads/main\n");
        await ui.Until(() => ui.Window.ActiveTab.Branch?.Name == "main");
        ui.Window.OpenPath(Path.Combine(ui.Root, "plain"));
        await ui.Until(() => !Chip().IsVisible);
    });

    private static Border[] SideRows(UiHost ui) => ui.Window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("side")).ToArray();
    private static Border? SideRow(UiHost ui, string name) => SideRows(ui).FirstOrDefault(b => Avalonia.Automation.AutomationProperties.GetName(b) == name);

    [Fact]
    public Task Sidebar_tree_expands_navigates_and_follows_changes() => UiHost.Run(async ui =>
    {
        ui.File("ツリー/子/孫/a.txt");
        ui.File("ツリー/b.txt");
        await ui.Open();
        var top = Path.Combine(ui.Root, "ツリー");
        Settings.TogglePin(top);
        try
        {
            void Arrow(string name)
            {
                var arrow = SideRow(ui, name)!.GetVisualDescendants().OfType<Button>().First();
                ui.Click(arrow.TranslatePoint(new Point(8, 12), ui.Window)!.Value);
            }
            await ui.Until(() => SideRow(ui, "ツリー") is { Bounds.Width: > 0 });
            Arrow("ツリー");
            await ui.Until(() => SideRow(ui, "子") is { Bounds.Width: > 0 });
            Assert.Equal(ui.Root, ui.Window.ActiveTab.Location); // 矢印では移動しない
            Assert.Null(SideRow(ui, "b.txt"));
            Arrow("子");
            await ui.Until(() => SideRow(ui, "孫") is { Bounds.Width: > 0 });
            ui.Click(SideRow(ui, "孫")!.TranslatePoint(new Point(90, 14), ui.Window)!.Value);
            await ui.Until(() => ui.Names is ["a.txt"]);
            Assert.Contains("active", SideRow(ui, "孫")!.Classes);
            ui.Window.OpenPath(top);
            await ui.Until(() => ui.Names.Length == 2);
            ui.Press(Key.N, Cmd | Shift);
            await ui.Until(() => SideRow(ui, "新しいフォルダ") is not null);
            ui.Press(Key.Escape);
            Arrow("ツリー");
            await ui.Until(() => SideRow(ui, "子") is null);
        }
        finally { Settings.TogglePin(top); }
    });

    [Fact]
    public Task Theme_is_applied_and_saved() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        await ui.Open();
        try
        {
            Settings.SetTheme(ThemeChoice.Dark);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, ui.Window.ActualThemeVariant);
            Settings.SetTheme(ThemeChoice.Light);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Light, ui.Window.ActualThemeVariant);
            Settings.Load();
            Assert.Equal(ThemeChoice.Light, Settings.Data.Theme);
        }
        finally { Settings.SetTheme(ThemeChoice.System); }
        Assert.Equal(Avalonia.Styling.ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
    });

    [Fact]
    public Task Permanent_delete_asks_and_enter_does_not_delete() => UiHost.Run(async ui =>
    {
        ui.File("a.txt");
        ui.File("b.txt");
        await ui.Open();
        ui.Select("a.txt");
        ui.Press(Key.Back, Cmd | Alt);
        await ui.Until(() => ui.Window.Dialogs.IsOpen);
        ui.Press(Key.Enter);
        await ui.Until(() => !ui.Window.Dialogs.IsOpen);
        Assert.True(File.Exists(Path.Combine(ui.Root, "a.txt")));
        ui.Press(Key.Back, Cmd | Alt);
        await ui.Until(() => ui.Window.Dialogs.IsOpen);
        ui.Window.Dialogs.GetVisualDescendants().OfType<Button>().First(b => b.Content is "完全に削除").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ui.Until(() => ui.Names is ["b.txt"]);
        Assert.False(Directory.Exists(ui.Root + "-trash"));
    });

    [Fact]
    public Task Address_bar_suggests_folders() => UiHost.Run(async ui =>
    {
        ui.File("資料/一覧/a.txt");
        ui.File("資料の控え/b.txt");
        await ui.Open();
        Border[] Rows() => ui.Window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("suggestion")).ToArray();
        ui.Press(Key.L, Cmd);
        ui.Type(ui.Root + "/資");
        await ui.Until(() => Rows().Length == 2);
        ui.Press(Key.Tab);
        await ui.Until(() => Rows().Length == 1);
        ui.Press(Key.Down);
        ui.Press(Key.Enter);
        await ui.Until(() => ui.Names is ["a.txt"]);
        Assert.Empty(Rows());
        Assert.Equal(Path.Combine(ui.Root, "資料/一覧"), ui.Window.ActiveTab.Location);
    });

    [Fact]
    public Task Tabs_are_reordered_by_dragging() => UiHost.Run(async ui =>
    {
        foreach (var name in new[] { "一", "二", "三" }) ui.Folder(name);
        await ui.Open(Path.Combine(ui.Root, "一"));
        ui.Window.AddTab(Path.Combine(ui.Root, "二"));
        ui.Window.AddTab(Path.Combine(ui.Root, "三"));
        await ui.Until(() => ui.Window.Tabs.All(t => !t.IsLoading));
        Point Tab(string name) => ui.Window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("tab") && Avalonia.Automation.AutomationProperties.GetName(b) == name).TranslatePoint(new Point(50, 15), ui.Window)!.Value;
        var (from, to) = (Tab("一"), Tab("三"));
        ui.Window.MouseDown(from, MouseButton.Left);
        ui.Window.MouseMove(from + new Point(20, 0), RawInputModifiers.LeftMouseButton);
        ui.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        ui.Window.MouseUp(to, MouseButton.Left);
        Assert.Equal(["二", "三", "一"], ui.Window.Tabs.Select(t => t.Title));
        Assert.Equal("一", ui.Window.ActiveTab.Title);
        ui.Window.MouseMove(from, RawInputModifiers.None);
        Assert.Equal("一", ui.Window.Tabs[2].Title);
    });
}
