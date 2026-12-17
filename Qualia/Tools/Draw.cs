using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace Qualia.Tools;

public static class Rects
{
    private const int POOL_SIZE = 50;
    private static int s_pointer = -1;
    private static readonly Rect[] s_pool = new Rect[POOL_SIZE];

    //[MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref Rect Get(double x, double y, double width, double height)
    {
        if (++s_pointer >= POOL_SIZE)
        {
            s_pointer = 0;
        }

        ref var rect = ref s_pool[s_pointer];

        rect.X = x;
        rect.Y = y;
        rect.Width = width;
        rect.Height = height;

        return ref rect;
    }
}

public static class Points
{
    private const int POOL_SIZE = 50;
    private static int s_pointer = -1;
    private static readonly Point[] s_pool = new Point[POOL_SIZE];

    //[MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref Point Get(double x, double y)
    {
        if (++s_pointer >= POOL_SIZE)
        {
            s_pointer = 0;
        }

        ref var point = ref s_pool[s_pointer];

        point.X = x;
        point.Y = y;

        return ref point;
    }
}

public static class ColorsX
{
    public static readonly Color White = Colors.White;
    public static readonly Color Wheat = Colors.Wheat;
    public static readonly Color Green = Colors.Green;
    public static readonly Color Blue = Colors.Blue;
    public static readonly Color Red = Colors.Red;
    public static readonly Color Gray = Colors.Gray;
    public static readonly Color LightGray = Colors.LightGray;
    public static readonly Color Silver = Colors.Silver;
    public static readonly Color Lime = Colors.Lime;
    public static readonly Color Orange = Colors.Orange;
    public static readonly Color Lavender = Colors.Lavender;
    public static readonly Color Black = Colors.Black;
    public static readonly Color Yellow = Colors.Yellow;
    public static readonly Color Tomato = Colors.Tomato;
}

public static class RenderSettings
{
    private static readonly double s_halfPixelSize;

    static RenderSettings()
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        var dpiProperty = typeof(SystemParameters).GetProperty("Dpi", flags);

        Dpi = (int)dpiProperty.GetValue(null, null);
        PixelSize = 96.0 / Dpi;
        PixelsPerDip = Dpi / 96.0;
        s_halfPixelSize = PixelSize / 2;
    }

    public static double PixelSize { get; private set; }

    public static int Dpi { get; private set; }

    public static double PixelsPerDip { get; private set; }

    public static double SnapToPixels(double value)
    { 
        value += s_halfPixelSize;
        var div = (value * 1000) / (PixelSize * 1000);

        return (int)div * PixelSize; // int?
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Scale(double x)
    {
        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ScaleThickness(double x)
    {
        return SnapToPixels(x);
    }
}

public static class Draw
{
    // Frozen pens by color and thickness. The number of colors given by GetColor(double) is limited.
    [ThreadStatic]
    private static Dictionary<(Color Color, double Thickness), Pen> s_cachedPens;

    // Frozen brushes by color.
    [ThreadStatic]
    private static Dictionary<Color, Brush> s_cachedBrushes;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static System.Drawing.Color MediaColorToSystemColor(in Color wpfColor)
    {
        return System.Drawing.Color.FromArgb(wpfColor.A, wpfColor.R, wpfColor.G, wpfColor.B); ;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color SystemColorToMediaColor(in System.Drawing.Color color)
    {
        return Color.FromArgb(color.A, color.R, color.G, color.B);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color GetColor(byte alpha, in Color color)
    {
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color GetColor(byte r, byte g, byte b)
    {
        return Color.FromRgb(r, g, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color GetColor(double v, byte alpha = 255)
    {
        var s = MathX.Sign(v);

        v = MathX.Abs(2 / (1 + Math.Exp(-v * 4)) - 1);

        if (v > 1)
        {
            v = 1;
        }

        if (s >= 0)
        {
            return Color.FromArgb(alpha, (byte)(255 * v), (byte)(50 * v), (byte)(50 * v));
        }

        return Color.FromArgb(alpha, (byte)(50 * v), (byte)(50 * v), (byte)(255 * v));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color GetColorDradient(in Color fromColor, in Color toColor, byte alpha, double fraction)
    {
        if (fraction > 1)
        {
            fraction = 1;
        }
        else if (fraction < 0)
        {
            fraction = 0;
        }

        return Color.FromArgb(alpha,
            (byte)(fromColor.R - fraction * (fromColor.R - toColor.R)),
            (byte)(fromColor.G - fraction * (fromColor.G - toColor.G)),
            (byte)(fromColor.B - fraction * (fromColor.B - toColor.B)));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color GetColorDradient(in Color fromColor, in Color zeroColor, in Color toColor, byte alpha, double fraction)
    {
        if (fraction < 0.5)
        {
            return GetColorDradient(in fromColor, in zeroColor, alpha, fraction * 2);
        }

        return GetColorDradient(in zeroColor, in toColor, alpha, 2 * (fraction - 0.5));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Brush GetBrush(double v, byte alpha = 255)
    {
        var color = GetColor(v, alpha);
        return GetBrush(in color);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Brush GetBrush(in Color color)
    {
        return new SolidColorBrush(color);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Pen GetPen(double v, double width = 1, byte alpha = 255)
    {
        width *= RenderSettings.PixelSize;

        if (width == 0)
        {
            width = MathX.Abs(v) <= 1 ? 1 : (double)MathX.Abs(v);
            alpha = alpha == 255 ? (byte)(alpha / (1 + (width - 1) / 2)) : alpha;
        }

        return new(GetBrush(v, alpha), RenderSettings.ScaleThickness(width));
    }

    // The same brush as GetBrush(color) gives, but shared and frozen: it must not be modified.
    // Use it only for colors from a limited set, the cache is never cleared.
    public static Brush GetCachedBrush(in Color color)
    {
        s_cachedBrushes ??= new();

        if (!s_cachedBrushes.TryGetValue(color, out var brush))
        {
            brush = GetBrush(in color);
            brush.Freeze();
            s_cachedBrushes.Add(color, brush);
        }

        return brush;
    }

    // The same pen as GetPen(v) gives, but shared and frozen: it must not be modified.
    public static Pen GetCachedPen(double v)
    {
        return GetCachedPen(v, RenderSettings.ScaleThickness(RenderSettings.PixelSize));
    }

    public static Pen GetCachedPen(double v, double thickness)
    {
        return GetCachedPen(GetColor(v), thickness);
    }

    // The same pen as GetPen(color) gives, but shared and frozen: it must not be modified.
    public static Pen GetCachedPen(in Color color)
    {
        return GetCachedPen(in color, RenderSettings.ScaleThickness(RenderSettings.PixelSize));
    }

    private static Pen GetCachedPen(in Color color, double thickness)
    {
        s_cachedPens ??= new();

        if (!s_cachedPens.TryGetValue((color, thickness), out var pen))
        {
            pen = new(GetCachedBrush(in color), thickness);
            pen.Freeze();
            s_cachedPens.Add((color, thickness), pen);
        }

        return pen;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Pen GetPen(in Color color, double width = 1)
    {
        return new(GetBrush(in color), RenderSettings.ScaleThickness(width * RenderSettings.PixelSize));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color GetRandomColor(byte offsetFromTop, in Color baseColor)
    {
        var rand = Rand.RandomFlat.Next(offsetFromTop);
        return Color.FromArgb(255,
            (byte)(MathX.Max(baseColor.R - offsetFromTop, 0) + rand),
            (byte)(MathX.Max(baseColor.G - offsetFromTop, 0) + rand),
            (byte)(MathX.Max(baseColor.B - offsetFromTop, 0) + rand));
    }
}