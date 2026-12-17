using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Qualia.Tools;

namespace Qualia.Controls.Base;

public sealed class CanvasControl : Panel
{
    private readonly VisualCollection _visuals;

    private readonly Func<double, double> _scaleFunc = RenderSettings.Scale;

    public CanvasControl()
    {
        _visuals = new VisualCollection(this);
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        SetValue(RenderOptions.EdgeModeProperty, EdgeMode.Aliased);
    }

    public void Clear()
    {
        _visuals.Clear();
    }

    public void DrawRectangle(Brush brush, Pen pen, ref Rect rect)
    {
        using var g = OpenVisual();

        rect.X = _scaleFunc(rect.X);
        rect.Y = _scaleFunc(rect.Y);
        rect.Width = _scaleFunc(rect.Width);
        rect.Height = _scaleFunc(rect.Height);

        g.DrawRectangle(brush, pen, rect);
    }

    public void DrawRectangle(Brush brush, Pen pen, ref Point leftUpConer, double width, double height)
    {
        using var g = OpenVisual();

        ref var rect = ref Rects.Get(leftUpConer.X, leftUpConer.Y, width, height);

        rect.X = _scaleFunc(rect.X);
        rect.Y = _scaleFunc(rect.Y);
        rect.Width = _scaleFunc(rect.Width);
        rect.Height = _scaleFunc(rect.Height);

        g.DrawRectangle(brush, pen, rect);
    }

    public void DrawText(FormattedText text, ref Point point, double angle = 0)
    {
        using var g = OpenVisual();

        point.X = _scaleFunc(point.X);
        point.Y = _scaleFunc(point.Y);

        if (angle != 0)
        {
            RotateTransform rt = new()
            {
                Angle = angle
            };
            g.PushTransform(rt);
        }

        g.DrawText(text, point);

        if (angle != 0)
        {
            g.Pop();
        }
    }

    public void DrawLine(Pen pen, ref Point point1, ref Point point2)
    {
        using var g = OpenVisual();

        point1.X = _scaleFunc(point1.X);
        point1.Y = _scaleFunc(point1.Y);
        point2.X = _scaleFunc(point2.X);
        point2.Y = _scaleFunc(point2.Y);

        g.DrawLine(pen, point1, point2);
    }

    public void DrawLineHorizontal(Pen pen, ref Point point, double width)
    {
        DrawLine(pen, ref point, ref Points.Get(point.X + width, point.Y));
    }

    public void DrawLineVertical(Pen pen, ref Point point, double height)
    {
        DrawLine(pen, ref point, ref Points.Get(point.X, point.Y + height));
    }

    public void DrawEllipse(Brush brush, Pen pen, ref Point center, double radiusX, double radiusY)
    {
        using var g = OpenVisual();

        center.X = _scaleFunc(center.X);
        center.Y = _scaleFunc(center.Y);
        radiusX = _scaleFunc(radiusX);
        radiusY = _scaleFunc(radiusY);

        g.DrawEllipse(brush, pen, center, radiusX, radiusY);
    }
 
    protected override int VisualChildrenCount => _visuals.Count;

    protected override Visual GetVisualChild(int index)
    {
        if (index < 0 || index >= _visuals.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return _visuals[index];
    }
    
    // Opens one visual for a batch of primitives: a visual per primitive is too expensive when there are many of them.
    // The caller must dispose the context.
    public DrawingContext OpenVisual()
    {
        DrawingVisual dv = new();
        _visuals.Add(dv);

        return dv.RenderOpen();
    }
}