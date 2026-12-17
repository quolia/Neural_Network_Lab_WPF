using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Qualia.Controls.Base;
using Qualia.Models;
using Qualia.Tools;

namespace Qualia.Controls.Presenter;

public delegate ref Point GetPointDelegate(PlotterStatistics.PlotPointsList plotPoints,
    PlotterStatistics.PlotPoint plotPoint,
    long timeTicks);

public sealed partial class PlotterPresenter : BaseUserControl
{
    private const int AXIS_OFFSET = 6;
    private bool _isBaseRedrawNeeded;

    private readonly Typeface _font = new(new FontFamily("Tahoma"),
        FontStyles.Normal,
        FontWeights.Bold,
        FontStretches.Normal);

    private readonly Typeface _fontLabels = new(new FontFamily("Tahoma"),
        FontStyles.Normal,
        FontWeights.Bold,
        FontStretches.Normal);

    private readonly Pen _penBlack = Draw.GetPen(in ColorsX.Black);
    private readonly Pen _penLightGray = Draw.GetPen(in ColorsX.LightGray);

    private readonly Brush _labelBackground = Draw.GetCachedBrush(Draw.GetColor(150, in ColorsX.White));

    private readonly FormattedText[] _timeLabels = new FormattedText[10];
    private readonly FormattedText[] _percentLabels = new FormattedText[10];

    private readonly FormattedText _textPercent;
    private readonly FormattedText _textCost;

    public PlotterPresenter()
        : base(0)
    {
        InitializeComponent();

        _penBlack.Freeze();
        _penLightGray.Freeze();

        _textPercent = CreateText("Percent", _fontLabels, 9, Draw.GetCachedBrush(in ColorsX.Tomato));
        _textCost = CreateText("Cost", _fontLabels, 9, Draw.GetCachedBrush(in ColorsX.Tomato));

        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        SetValue(RenderOptions.EdgeModeProperty, EdgeMode.Aliased);

        CtlDataCanvas.SizeChanged += PlotterPresenter_OnSizeChanged;
    }

    private void PlotterPresenter_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _isBaseRedrawNeeded = true;
    }

    public void OptimizePlotPointsCount(NetworkDataModel network)
    {
        while (network != null)
        {
            if (!network.IsEnabled)
            {
                network = network.Next;
                continue;
            }

            LinearOptimization(network.PlotterStatistics.PercentData, GetPointPercentData);
            LinearOptimization(network.PlotterStatistics.CostData, GetPointCostData);

            DensityOptimization(network.PlotterStatistics.PercentData, GetPointPercentData);
            DensityOptimization(network.PlotterStatistics.CostData, GetPointCostData);

            network.PlotterStatistics.CopyForRender = new(network.PlotterStatistics);

            network = network.Next;
        }
    }

    public void DrawPlot(NetworkDataModel network, NetworkDataModel selectedNetwork)
    {
        if (_isBaseRedrawNeeded)
        {
            RenderPlotter();
            _isBaseRedrawNeeded = false;
        }

        CtlDataCanvas.Clear();

        // Everything is drawn in one visual: a visual for every point and line is too expensive.
        using var g = CtlDataCanvas.OpenVisual();

        var firstNetwork = network;

        while (network != null)
        { 
            if (!network.IsEnabled)
            {
                network = network.Next;
                continue;
            }

            RenderData(g,
                network.PlotterStatistics.CopyForRender.PercentData,
                Draw.GetColor(220, network.Color),
                GetPointPercentData,
                false);

            RenderData(g,
                network.PlotterStatistics.CopyForRender.CostData,
                Draw.GetColor(150, network.Color),
                GetPointCostData,
                true);

            network = network.Next;
        }

        if (selectedNetwork == null || selectedNetwork.PlotterStatistics.PercentData.Count == 0 || !selectedNetwork.IsEnabled)
        {
            selectedNetwork = firstNetwork;
        }

        if (selectedNetwork != null && selectedNetwork.PlotterStatistics.PercentData.Count > 0)
        {
            DrawLabel(g,
                selectedNetwork.PlotterStatistics.PercentData,
                in selectedNetwork.Color);

            RenderPlotterLabels(g, selectedNetwork.PlotterStatistics.PercentData);
        }
    }

    private void RenderPlotter()
    {
        CtlBaseCanvas.Clear();

        var step = (ActualWidth - AXIS_OFFSET) / 10;
        var y = ActualHeight - AXIS_OFFSET - AXIS_OFFSET / 2;
        double x;

        for (x = 0; x < 11; ++x)
        {
            CtlBaseCanvas.DrawLine(_penLightGray,
                ref Points.Get(AXIS_OFFSET + step * x, y),
                ref Points.Get(AXIS_OFFSET + step * x, 0));

            CtlBaseCanvas.DrawLine(_penBlack,
                ref Points.Get(AXIS_OFFSET + step * x, y),
                ref Points.Get(AXIS_OFFSET + step * x, y + AXIS_OFFSET));
        }

        step = (ActualHeight - AXIS_OFFSET) / 10;
        x = AXIS_OFFSET / 2;

        for (y = 0; y < 11; ++y)
        {
            CtlBaseCanvas.DrawLine(_penLightGray,
                ref Points.Get(x,
                    ActualHeight - AXIS_OFFSET - step * y),
                ref Points.Get(ActualWidth,
                    ActualHeight - AXIS_OFFSET - step * y));

            CtlBaseCanvas.DrawLine(_penBlack,
                ref Points.Get(x,
                    ActualHeight - AXIS_OFFSET - step * y),
                ref Points.Get(x + AXIS_OFFSET,
                    ActualHeight - AXIS_OFFSET - step * y));
        }

        CtlBaseCanvas.DrawLine(_penBlack,
            ref Points.Get(AXIS_OFFSET, 0),
            ref Points.Get(AXIS_OFFSET, ActualHeight));

        CtlBaseCanvas.DrawLine(_penBlack,
            ref Points.Get(0, ActualHeight - AXIS_OFFSET),
            ref Points.Get(ActualWidth, ActualHeight - AXIS_OFFSET));
    }

    private void RenderPlotterLabels(DrawingContext g, PlotterStatistics.PlotPointsList pointsData)
    {
        var step_x = (ActualWidth - AXIS_OFFSET) / 10;
        var step_y = (ActualHeight - AXIS_OFFSET) / 10;

        var y = ActualHeight / 2 - AXIS_OFFSET - AXIS_OFFSET / 2;
        double x;

        // Render time-line.

        var ticks = pointsData.Last().TimeTicks - pointsData[0].TimeTicks;

        for (x = 1; x < 10; ++x)
        {
            var text = GetLabelText(_timeLabels,
                (int)x,
                TimeSpan.FromTicks((long)(ticks / 10 * x)).ToString(Culture.TimeFormat, Culture.Current));

            var textY = text.Width * 1.5 < step_x || x % 2 == 1 ? y : y - text.Height * 1.2;

            g.DrawRectangle(_labelBackground,
                null,
                new(AXIS_OFFSET - text.Width / 2 + step_x * x - 5, textY, text.Width + 10, text.Height));

            g.DrawText(text, new(AXIS_OFFSET - text.Width / 2 + step_x * x, textY));
        }

        // Render percent-line.

        for (y = 1; y < 10; ++y)
        {
            if (y == 5)
            {
                continue;
            }

            var text = GetLabelText(_percentLabels, (int)y, Converter.IntToText((long)y * 10));

            Point point = new(ActualWidth / 2 - text.Width / 2 + AXIS_OFFSET / 2,
                ActualHeight - AXIS_OFFSET - step_y * y - text.Height / 2);

            g.DrawRectangle(_labelBackground, null, new(point.X, point.Y, text.Width, text.Height));
            g.DrawText(text, point);
        }
    }

    // FormattedText is expensive to create, so it is kept until the text of the label is changed.
    private FormattedText GetLabelText(FormattedText[] labels, int index, string text)
    {
        if (labels[index]?.Text != text)
        {
            labels[index] = CreateText(text, _fontLabels, 9, Draw.GetCachedBrush(in ColorsX.Gray));
        }

        return labels[index];
    }

    private static FormattedText CreateText(string text, Typeface font, double size, Brush brush)
    {
        return new(text,
            Culture.Current,
            FlowDirection.LeftToRight,
            font,
            size,
            brush,
            RenderSettings.PixelsPerDip);
    }

    private void RenderData(DrawingContext g,
        PlotterStatistics.PlotPointsList pointsData,
        in Color color,
        GetPointDelegate getPoint,
        bool isDrawingCost)
    {
        if (pointsData == null || !pointsData.Any())
        {
            return;
        }

        const double RECT_SIZE = 4;
        const double CIRC_SIZE = 5;

        var pen = Draw.GetCachedPen(in color);

        var lastPointData = pointsData.Last();
        var ticks = lastPointData.TimeTicks - pointsData[0].TimeTicks;
        var prevPoint = getPoint(pointsData, pointsData[0], ticks);

        foreach (var pointData in pointsData)
        {
            var point = getPoint(pointsData, pointData, ticks);

            g.DrawLine(pen, prevPoint, point);

            if (isDrawingCost)
            {
                g.DrawRectangle(pen.Brush,
                    pen,
                    new(point.X - RECT_SIZE / 2, point.Y - RECT_SIZE / 2, RECT_SIZE, RECT_SIZE));
            }
            else
            {
                g.DrawEllipse(pen.Brush, pen, point, CIRC_SIZE / 2, CIRC_SIZE / 2);
            }

            prevPoint = point;
        }

        // Draw plotter labels "Percent" and "Cost".
        g.DrawText(isDrawingCost ? _textCost : _textPercent,
            new(prevPoint.X - (isDrawingCost ? 25 : 40), prevPoint.Y + 5));
    }

    private void DrawLabel(DrawingContext g,
        PlotterStatistics.PlotPointsList pointsData,
        in Color color)
    {
        var text = CreateText(TimeSpan.FromTicks(pointsData.Last().TimeTicks - pointsData[0].TimeTicks)
                                  .ToString(Culture.TimeFormat, Culture.Current)
                              + " / "
                              + Converter.DoubleToText(pointsData.Last().Value, "N6", true)
                              + " %",
            _font,
            10,
            Draw.GetCachedBrush(in color));

        g.DrawRectangle(_labelBackground,
            null,
            new((ActualWidth - AXIS_OFFSET - text.Width) / 2 - 5,
                ActualHeight - AXIS_OFFSET - 20,
                text.Width + 10,
                text.Height));

        g.DrawText(text,
            new((ActualWidth - AXIS_OFFSET - text.Width) / 2,
                ActualHeight - AXIS_OFFSET - 20));
    }

    private ref Point GetPointPercentData(PlotterStatistics.PlotPointsList pointsData,
        PlotterStatistics.PlotPoint plotPoint,
        long ticks)
    {
        var pointData0 = pointsData[0];

        var pointX = ticks == 0
            ? AXIS_OFFSET
            : AXIS_OFFSET + (ActualWidth - AXIS_OFFSET) * (plotPoint.TimeTicks - pointData0.TimeTicks) / ticks;

        var pointY = (ActualHeight - AXIS_OFFSET) * (1 - plotPoint.Value / 100);

        return ref Points.Get(pointX, pointY);
    }

    private ref Point GetPointCostData(PlotterStatistics.PlotPointsList pointsData,
        PlotterStatistics.PlotPoint plotPoint,
        long ticks)
    {
        var pointData0 = pointsData[0];
        var pointX = ticks == 0
            ? AXIS_OFFSET
            : AXIS_OFFSET + (ActualWidth - AXIS_OFFSET) * (plotPoint.TimeTicks - pointData0.TimeTicks) / ticks;

        var pointY = (ActualHeight - AXIS_OFFSET) * (1 - MathX.Min(1, plotPoint.Value));

        return ref Points.Get(pointX, pointY);
    }

    // Removes the points that are not needed, because without them the plot looks the same:
    // the points that lie in one heap, and a point that lies on the line between its neighbours.
    // The points are added to the end of the plot all the time, so one pass from the beginning is enough.
    private void LinearOptimization(PlotterStatistics.PlotPointsList pointsData,
        GetPointDelegate getPoint)
    {
        const double VANISH_AREA = 3.5;
        const double LINE_TOLERANCE = 4; // The max vertical distance in pixels from a removed point to the line.
        const double MIN_HEIGHT = 200; // On a lower plot the tolerance would be a big part of the scale.
        const int MIN_POINTS_COUNT = 10;

        // The points keep the limits of the line, so they must not depend on the size of the plot.
        var height = ActualHeight - AXIS_OFFSET;
        var tolerance = LINE_TOLERANCE / MathX.Max(height, MIN_HEIGHT);

        if (pointsData.Count <= MIN_POINTS_COUNT || height <= 0)
        {
            return;
        }

        var scaleY = MathX.Max(1, MIN_HEIGHT / height);

        RemoveHeaps(pointsData, getPoint, scaleY, MIN_POINTS_COUNT);

        var count = pointsData.Count;

        var ticks = pointsData.Last().TimeTicks - pointsData[0].TimeTicks;

        // The points are moved to the beginning of the list over the removed ones.
        var keptCount = 1;
        var previousPoint = getPoint(pointsData, pointsData[0], ticks);
        var point = getPoint(pointsData, pointsData[1], ticks);

        for (var i = 1; i < count - 1; ++i)
        {
            var previousData = pointsData[keptCount - 1];
            var pointData = pointsData[i];
            var nextData = pointsData[i + 1];
            var nextPoint = getPoint(pointsData, nextData, ticks);

            var isRemoved = keptCount + (count - i) > MIN_POINTS_COUNT
                            && (previousData.TryDrawLineOver(pointData,
                                    nextData,
                                    previousPoint.Y / height,
                                    point.Y / height,
                                    nextPoint.Y / height,
                                    tolerance)
                                || point.X - previousPoint.X < VANISH_AREA
                                && MathX.Abs(point.Y - previousPoint.Y) * scaleY < VANISH_AREA);

            if (isRemoved)
            {
                previousData.OnNextRemoved(pointData);
            }
            else
            {
                pointsData[keptCount++] = pointData;
                previousPoint = point;
            }

            point = nextPoint;
        }

        pointsData[keptCount++] = pointsData[count - 1];
        pointsData.RemoveRange(keptCount, count - keptCount);
    }

    // A heap is the points whose markers cover each other, because they are too close in time.
    // Only the highest and the lowest points of a heap are kept, so the range of the values stays the same.
    // A low heap is replaced with one point.
    private static void RemoveHeaps(PlotterStatistics.PlotPointsList pointsData,
        GetPointDelegate getPoint,
        double scaleY,
        int minPointsCount)
    {
        const double HEAP_WIDTH = 8;
        const double LOW_HEAP_HEIGHT = 5; // The size of a marker.
        const double MAX_DISTANCE = 4; // From a removed point to the line between the highest and the lowest ones.

        var count = pointsData.Count;
        var ticks = pointsData.Last().TimeTicks - pointsData[0].TimeTicks;

        // The first point is the beginning of the time-line, and the last one is the current state. They are always kept.
        var keptCount = 1;
        var start = 1;

        while (start < count - 1)
        {
            var startPoint = getPoint(pointsData, pointsData[start], ticks);
            var (top, bottom) = (startPoint, startPoint);
            var (topIndex, bottomIndex) = (start, start);

            var end = start + 1;
            for (; end < count - 1; ++end)
            {
                var point = getPoint(pointsData, pointsData[end], ticks);
                if (point.X - startPoint.X >= HEAP_WIDTH)
                {
                    break;
                }

                if (point.Y < top.Y)
                {
                    (top, topIndex) = (point, end);
                }
                else if (point.Y > bottom.Y)
                {
                    (bottom, bottomIndex) = (point, end);
                }
            }

            var isLowHeap = (bottom.Y - top.Y) * scaleY < LOW_HEAP_HEIGHT;

            for (var i = start; i < end; ++i)
            {
                var pointData = pointsData[i];

                var isRemoved = keptCount + (count - i) > minPointsCount
                                && (isLowHeap
                                    ? i != start
                                    : i != topIndex
                                      && i != bottomIndex
                                      && GetDistanceToLine(getPoint(pointsData, pointData, ticks), top, bottom) * scaleY < MAX_DISTANCE);

                if (isRemoved)
                {
                    pointsData[keptCount - 1].OnNextRemoved(pointData);
                }
                else
                {
                    pointsData[keptCount++] = pointData;
                }
            }

            start = end;
        }

        pointsData[keptCount++] = pointsData[count - 1];
        pointsData.RemoveRange(keptCount, count - keptCount);
    }

    private static double GetDistanceToLine(Point point, Point lineStart, Point lineEnd)
    {
        var line = lineEnd - lineStart;
        var position = MathX.Max(0, MathX.Min(1, (point - lineStart) * line / line.LengthSquared));

        return (point - (lineStart + position * line)).Length;
    }

    private static void DensityOptimization(PlotterStatistics.PlotPointsList pointsData,
        GetPointDelegate getPoint)
    {
        const int VANISH_AREA = 6;
        const int MIN_POINTS_COUNT = 10;

        while (true)
        {
            if (pointsData.Count <= MIN_POINTS_COUNT)
            {
                return;
            }

            for (var i = Rand.RandomFlat.Next() % 3; i < pointsData.Count - MIN_POINTS_COUNT; ++i)
            {
                var ticks = pointsData.Last().TimeTicks - pointsData[0].TimeTicks;

                ref var point0 = ref getPoint(pointsData, pointsData[i], ticks);
                ref var point5 = ref getPoint(pointsData, pointsData[i + 5], ticks);

                if (MathX.Abs(point0.X - point5.X) < VANISH_AREA)
                {
                    List<Point> points = new()
                    {
                        getPoint(pointsData, pointsData[i + 1], ticks),
                        getPoint(pointsData, pointsData[i + 2], ticks),
                        getPoint(pointsData, pointsData[i + 3], ticks),
                        getPoint(pointsData, pointsData[i + 4], ticks),
                    };

                    var maxY = points.Max(p => p.Y);
                    var minY = points.Min(p => p.Y);

                    for (var n = 0; n < points.Count; ++n)
                    {
                        if (points[n].Y < maxY && points[n].Y > minY)
                        {
                            pointsData.AddToRemove(pointsData[i + n + 1]);
                        }
                    }

                    i += points.Count;
                }

                if (pointsData.Count - pointsData.PointsToRemoveCount < MIN_POINTS_COUNT)
                {
                    break;
                }
            }

            if (pointsData.PointsToRemoveCount == 0)
            {
                return;
            }

            pointsData.CommitRemove();
        }
    }

    public void Clear()
    {
        DrawPlot(null, null);
    }
}