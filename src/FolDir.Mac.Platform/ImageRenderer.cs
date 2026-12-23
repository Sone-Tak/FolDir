using System.Runtime.InteropServices;

namespace ExploreMac.Platform;

/// <summary>画像を <see cref="IconPixels"/> に描く。どのスレッドからでも呼べる。</summary>
internal static unsafe partial class ImageRenderer
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const uint PremultipliedFirstLittleEndian = 2 | (2 << 12); // メモリ上で B, G, R, A の順
    private const int InterpolationHigh = 3;
    private const nuint SourceOver = 2;

    private static readonly nint Srgb = CreateSrgb();
    private static readonly nint NSGraphicsContext = ObjC.Class("NSGraphicsContext");
    private static readonly nint SaveState = ObjC.Sel("saveGraphicsState");
    private static readonly nint RestoreState = ObjC.Sel("restoreGraphicsState");
    private static readonly nint SetCurrentContext = ObjC.Sel("setCurrentContext:");
    private static readonly nint ContextWithCGContext = ObjC.Sel("graphicsContextWithCGContext:flipped:");
    private static readonly nint DrawInRect = ObjC.Sel("drawInRect:fromRect:operation:fraction:");

    internal static IconPixels? FromNSImage(nint image, int pixels) => Draw(pixels, pixels, context =>
    {
        // 現在の描画先はスレッドごとに持たれるので、他のスレッドの描画とは混ざらない。
        ObjC.Send(NSGraphicsContext, SaveState);
        ObjC.Send(NSGraphicsContext, SetCurrentContext,
            ObjC.SendWithBool(NSGraphicsContext, ContextWithCGContext, context, 0));
        ObjC.SendDraw(image, DrawInRect, new CGRect(0, 0, pixels, pixels), default, SourceOver, 1);
        ObjC.Send(NSGraphicsContext, RestoreState);
    });

    /// <summary>縦横比を保ち、長い辺を <paramref name="longestSide"/> にする。</summary>
    internal static IconPixels? FromCGImage(nint image, int longestSide)
    {
        double width = CGImageGetWidth(image), height = CGImageGetHeight(image);
        if (width < 1 || height < 1) return null;

        var scale = longestSide / Math.Max(width, height);
        var w = Math.Max(1, (int)Math.Round(width * scale));
        var h = Math.Max(1, (int)Math.Round(height * scale));
        return Draw(w, h, context => CGContextDrawImage(context, new CGRect(0, 0, w, h), image));
    }

    private static IconPixels? Draw(int width, int height, Action<nint> draw)
    {
        var pixels = new byte[checked(width * height * 4)];
        fixed (byte* data = pixels)
        {
            var context = CGBitmapContextCreate(
                data, (nuint)width, (nuint)height, 8, (nuint)width * 4, Srgb, PremultipliedFirstLittleEndian);
            if (context == 0) return null;
            CGContextSetInterpolationQuality(context, InterpolationHigh);
            draw(context);
            CGContextRelease(context);
        }
        return new IconPixels(width, height, pixels);
    }

    private static nint CreateSrgb() =>
        CGColorSpaceCreateWithName(ObjC.Constant("CoreGraphics", "kCGColorSpaceSRGB"));

    [LibraryImport(CoreGraphics)]
    private static partial nint CGColorSpaceCreateWithName(nint name);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreate(
        void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextRelease(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextSetInterpolationQuality(nint context, int quality);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextDrawImage(nint context, CGRect rect, nint image);

    [LibraryImport(CoreGraphics)]
    private static partial nuint CGImageGetWidth(nint image);

    [LibraryImport(CoreGraphics)]
    private static partial nuint CGImageGetHeight(nint image);
}
