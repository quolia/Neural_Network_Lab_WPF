using System;
using System.Collections.Generic;

namespace Qualia.Tools;

public class Statistics
{
    public long Rounds;
    public long CorrectRoundsTotal;
    public long CorrectRounds;
    public long CorrectRoundsInRow;
    public double Percent;
    public double MaxPercent;
    public double CostSum;
    public double CostSumTotal;
    public double CostAvg;

    public long TotalTicksElapsed;
    public long MicrosecondsPerPureRound;
    public double CurrentPureRoundsPerSecond;
    public double MaxPureRoundsPerSecond;
    public double CurrentLostRoundsPerSecond;
    public double MaxLostRoundsPerSecond;

    public string LastBadOutput;
    public double LastBadOutputActivation;
    public string LastBadInput;
    public double LastBadCost;
    public double LastBadTick;

    public string LastGoodOutput;
    public double LastGoodOutputActivation;
    public string LastGoodInput;
    public double LastGoodCost;

    public long First100PercentOnTick;
    public long Last100PercentOnTick;

    public long First100PercentOnRound;
    public long Last100PercentOnRound;

    public long LastInput;
    public long LastOutput;


    public long BlockedWeights;

    public Statistics Copy()
    {
        return (Statistics)MemberwiseClone();
    }
}

public sealed class PlotterStatistics
{
    public PlotterStatistics CopyForRender;

    public readonly PlotPointsList PercentData;
    public readonly PlotPointsList CostData;

    public PlotterStatistics()
    {
        PercentData = new();
        CostData = new();
    }

    public PlotterStatistics(PlotterStatistics from)
    {
        PercentData = from.PercentData.Copy();
        CostData = from.CostData.Copy();
    }

    public void Add(double percent, double cost, long currentTick)
    {
        PercentData.Add(new(percent, currentTick));
        CostData.Add(new(cost, currentTick));
    }

    public sealed class PlotPoint(double value, long timeTicks)
    {
        public readonly double Value = value;
        public readonly long TimeTicks = timeTicks;

        // The limits of the slope of the line from this point to the next one. While the slope is inside them,
        // the line passes near all the points removed between these two. Without the limits the removed points
        // would be forgotten, and after many small steps the line could go far away from them.
        private double _minSlope = double.NegativeInfinity;
        private double _maxSlope = double.PositiveInfinity;

        private bool IsLineOverRemovedPoints => _maxSlope < double.PositiveInfinity;

        /// <summary>
        /// Returns true if the line from this point to the next one can replace the point between them and all the points
        /// replaced before it: it passes not farther than the tolerance from each of them.
        /// </summary>
        public bool TryDrawLineOver(PlotPoint point, PlotPoint next, double y, double pointY, double nextY, double tolerance)
        {
            double time = point.TimeTicks - TimeTicks;
            double nextTime = next.TimeTicks - TimeTicks;

            if (time <= 0 || nextTime <= time || point.IsLineOverRemovedPoints)
            {
                return false;
            }

            var minSlope = Math.Max(_minSlope, (pointY - tolerance - y) / time);
            var maxSlope = Math.Min(_maxSlope, (pointY + tolerance - y) / time);
            var slope = (nextY - y) / nextTime;

            if (slope < minSlope || slope > maxSlope)
            {
                return false;
            }

            _minSlope = minSlope;
            _maxSlope = maxSlope;

            return true;
        }

        /// <summary>
        /// Must be called when the point after this one is removed. If that point had a line over other removed points,
        /// its limits are lost, so the line from this point must not be made longer any more.
        /// </summary>
        public void OnNextRemoved(PlotPoint point)
        {
            if (point.IsLineOverRemovedPoints)
            {
                _minSlope = double.PositiveInfinity;
                _maxSlope = double.NegativeInfinity;
            }
        }
    }

    public class PlotPointsList : List<PlotPoint>
    {
        private readonly List<PlotPoint> _pointsToRemove = new();

        public int PointsToRemoveCount => _pointsToRemove.Count;

        public PlotPoint Last()
        {
            return base[Count - 1];
        }

        public bool Any()
        {
            return Count > 0;
        }

        public void AddToRemove(PlotPoint point)
        {
            _pointsToRemove.Add(point);
        }

        public bool CommitRemove()
        {
            if (_pointsToRemove.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < _pointsToRemove.Count; ++i)
            {
                Remove(_pointsToRemove[i]);
            }

            _pointsToRemove.Clear();

            return true;
        }

        public PlotPointsList Copy()
        {
            return (PlotPointsList)MemberwiseClone();
        }
    }
}

public class RendererStatistics
{
    public static RendererStatistics Instance { get; private set; } = new();

    public long NetworkRenderTime;
    public long NetworkRenderTimeMax;
    public long NetworkFrames;
    public long NetworkFramesLost;

    public long StatisticsRenderTime;
    public long StatisticsRenderTimeMax;
    public long StatisticsFrames;
    public long StatisticsFramesLost;

    public long ErrorMatrixRenderTime;
    public long ErrorMatrixRenderTimeMax;
    public long ErrorMatrixFrames;
    public long ErrorMatrixFramesLost;

    public int NetworkFramesLostPercent() => (int)(NetworkFrames == 0 ? 0 : 100 * NetworkFramesLost / (double)NetworkFrames);
    public int StatisticsFramesLostPercent() => (int)(StatisticsFrames == 0 ? 0 : 100 * StatisticsFramesLost / (double)StatisticsFrames);
    public int ErrorMatrixFramesLostPercent() => (int)(ErrorMatrixFrames == 0 ? 0 : 100 * ErrorMatrixFramesLost / (double)ErrorMatrixFrames);

    public static void Reset()
    {
        Instance = new RendererStatistics();
    }

    public RendererStatistics Copy()
    {
        return (RendererStatistics)MemberwiseClone();
    }
}