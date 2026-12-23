namespace FolDir.Mac.Platform;

/// <summary>システム設定で選ばれているアクセントカラー。</summary>
public static unsafe class Accent
{
    private static readonly nint NSColor = ObjC.Class("NSColor");
    private static readonly nint NSColorSpace = ObjC.Class("NSColorSpace");
    private static readonly nint ControlAccentColor = ObjC.Sel("controlAccentColor");
    private static readonly nint SrgbColorSpace = ObjC.Sel("sRGBColorSpace");
    private static readonly nint UsingColorSpace = ObjC.Sel("colorUsingColorSpace:");
    private static readonly nint GetComponents = ObjC.Sel("getRed:green:blue:alpha:");

    public static (byte R, byte G, byte B) Current
    {
        get
        {
            using var pool = AutoreleasePool.Push();
            var color = ObjC.Send(ObjC.Send(NSColor, ControlAccentColor), UsingColorSpace,
                ObjC.Send(NSColorSpace, SrgbColorSpace));
            if (color == 0) return (0, 122, 255);

            double r, g, b, a;
            ObjC.SendColorComponents(color, GetComponents, &r, &g, &b, &a);
            return (ToByte(r), ToByte(g), ToByte(b));
        }
    }

    private static byte ToByte(double component) => (byte)Math.Round(Math.Clamp(component, 0, 1) * 255);
}
