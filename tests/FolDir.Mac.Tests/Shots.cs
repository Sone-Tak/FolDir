using SkiaSharp;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ExploreMac.App.Controls;

namespace ExploreMac.App.Tests;

/// <summary>見た目の確認用。EXPLOREMAC_SHOTS に保存先、EXPLOREMAC_SAMPLE に見本のフォルダを指定したときだけ動く。</summary>
[Collection("ui")] // 画面は 1 つのスレッドで動くため、並行させない
public class Shots
{
    private static readonly string? Out = Environment.GetEnvironmentVariable("EXPLOREMAC_SHOTS");
    private static readonly string? Sample = Environment.GetEnvironmentVariable("EXPLOREMAC_SAMPLE");

    [Fact]
    public Task Capture() => UiHost.Run(async ui =>
    {
        Assert.SkipWhen(Out is null || Sample is null, "保存先の指定がない");
        await ui.Open(Services.Places.HomePage);
        await ui.Shot(Out + "/home-light.png");
        await ui.Shot(Out + "/home-dark.png", true);
        ui.Window.OpenPath(Sample);
        await ui.Until(() => ui.Names.Length > 0);
        ui.Window.AddTab(Path.Combine(Sample, "写真"), false);
        ui.Select(ui.Names.First(n => n.EndsWith(".jpg") || n.EndsWith(".png")));
        await ui.Shot(Out + "/details-dark.png", true);
        await ui.Shot(Out + "/details-light.png");
        // ツリーを開き、パスの候補を出したところ
        Services.Settings.TogglePin(Sample);
        var sidebar = ui.Window.GetVisualDescendants().OfType<Views.Sidebar>().First();
        sidebar.Toggle("pin\n" + Sample, Sample);
        await ui.Shot(Out + "/tree-light.png");
        ui.Press(Avalonia.Input.Key.L, Avalonia.Input.RawInputModifiers.Meta);
        ui.Type(Sample + "/");
        await ui.Shot(Out + "/suggest-dark.png", true);
        ui.Press(Avalonia.Input.Key.Escape);
        ui.Press(Avalonia.Input.Key.Escape);
        Services.Settings.TogglePin(Sample);
        ui.Window.ActiveTab.SetView(Services.ViewMode.Tiles);
        await ui.Shot(Out + "/tiles-dark.png", true);
        await ui.Shot(Out + "/tiles-light.png");
        ui.Window.ActiveTab.SetView(Services.ViewMode.Details);
        _ = ui.Window.Dialogs.AskAsync("「見積書.pdf」はすでにあります", "「書類」に同じ名前の項目があります。置き換えると、今ある項目はゴミ箱に入ります。", ["置き換える", "両方残す", "スキップ", "中止"], "残りの項目にも同じ操作をする");
        await ui.Shot(Out + "/dialog-dark.png", true);
    });

    [Fact]
    public Task Menus() => UiHost.Run(async ui =>
    {
        Assert.SkipWhen(Out is null, "保存先の指定がない");
        ui.File("explore-mac/.git/HEAD", "ref: refs/heads/claude/project-thread-1kf7o6");
        ui.File("explore-mac/README.md");
        ui.File("website/.git/HEAD", "ref: refs/heads/main");
        ui.File("メモ.txt");
        ui.File("写真.zip");
        await ui.Open();
        async Task Menu(Avalonia.Point at, string name, bool dark)
        {
            ui.Window.MouseDown(at, Avalonia.Input.MouseButton.Right);
            ui.Window.MouseUp(at, Avalonia.Input.MouseButton.Right);
            await ui.Shot(Out + name, dark);
            ui.Press(Avalonia.Input.Key.Escape);
        }
        await Menu(ui.At("メモ.txt"), "/menu-file-dark.png", true);
        await Menu(ui.At("website"), "/menu-folder-light.png", false);
        ui.Window.ActiveTab.SetView(Services.ViewMode.Tiles);
        await ui.Shot(Out + "/git-tiles.png", true);
        ui.Window.ActiveTab.SetView(Services.ViewMode.Details);
        ui.Window.OpenPath(Path.Combine(ui.Root, "explore-mac"));
        await ui.Until(() => ui.Names.Length == 1);
        await Menu(ui.At("README.md") + new Avalonia.Point(60, 90), "/menu-blank-dark.png", true);
    });

    /// <summary>
    /// アプリのアイコンの元になる 1024px の絵。scripts/mac/make-icon.sh から使う。
    /// 重なったフォルダのタブをアイコンいっぱいに広げ、16px でも形が残るようにする。
    /// </summary>
    [Fact]
    public void Icon()
    {
        var file = Environment.GetEnvironmentVariable("EXPLOREMAC_ICON");
        Assert.SkipWhen(file is null, "保存先の指定がない");
        using var surface = SKSurface.Create(new SKImageInfo(1024, 1024, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        using var tile = new SKRoundRect(new SKRect(100, 100, 924, 924), 186);
        using (var shadow = new SKPaint { IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 12, 14, 14, SKColors.Black.WithAlpha(80)) })
            c.DrawRoundRect(tile, shadow);

        // 奥の色が縁ににじまないよう、中身を描き終えてからまとめて角丸に切り抜く。
        c.SaveLayer(null);
        using (var back = Fill("#2B80F0", "#0A3FA6", 100, 640)) c.DrawRect(100, 100, 824, 824, back);
        Sheet("M60 366a56 56 0 0 1 56-56h270c20 0 38 9 50 24l44 54c12 15 30 24 50 24h434v600H60z", "#A3DCFF", "#3C97F5", 310, 640);
        Sheet("M60 616a56 56 0 0 1 56-56h330c20 0 38-9 50-24l44-54c12-15 30-24 50-24h374v560H60z", "#FFE293", "#F9A01B", 458, 924);
        using (var layer = new SKPaint { BlendMode = SKBlendMode.DstIn })
        {
            c.SaveLayer(layer);
            using var mask = new SKPaint { IsAntialias = true };
            c.DrawRoundRect(tile, mask);
            c.Restore();
        }
        c.Restore();

        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        using var output = File.Create(file!);
        png.SaveTo(output);

        static SKPaint Fill(string top, string bottom, float from, float to) => new()
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, from), new SKPoint(0, to), [SKColor.Parse(top), SKColor.Parse(bottom)], SKShaderTileMode.Clamp),
        };

        void Sheet(string outline, string top, string bottom, float from, float to)
        {
            using var path = SKPath.ParseSvgPathData(outline);
            using (var shadow = new SKPaint { IsAntialias = true, ImageFilter = SKImageFilter.CreateDropShadowOnly(0, -8, 18, 18, SKColor.Parse("#7306215C")) }) c.DrawPath(path, shadow);
            using (var fill = Fill(top, bottom, from, to)) c.DrawPath(path, fill);
            // 上の縁だけに光を入れる。
            c.Save();
            c.ClipPath(path, antialias: true);
            using var light = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 10, Color = SKColors.White.WithAlpha(150) };
            c.DrawPath(path, light);
            c.Restore();
        }
    }
}
