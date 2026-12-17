using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace Qualia.Tools.Functions;

// Executes all the solutions of a task on the same data and finds the fastest one:
// 1. Warm-up. The measurements are dropped: at first the functions are executed as not optimized JIT code.
// 2. Analysis. A solution is excluded when it is proved to be slower than the best one.
// 3. If the difference is too small to be proved during the whole analysis, the lowest average time wins.
public class TaskSolutions(Type taskFunctionType)
{
    private const int WARM_UP_ROUNDS = 100_000;
    private const int ROUNDS_IN_BLOCK = 1_000;
    private const int MIN_BLOCKS_TO_EXCLUDE = 200;
    private const int MAX_BLOCKS = 2_000;
    private const int BLOCKS_BETWEEN_CHECKS = 50;

    // How many standard errors the difference of the average times must exceed. It is high, because the check is repeated many times.
    private const double SIGNIFICANCE = 5;

    // A round is dropped if a solution took that many times longer than its minimum: the thread was interrupted.
    private const double INTERRUPTION_RATIO = 50;

    public IList<Solution> Solutions => _solutions;

    private readonly List<Solution> _solutions = new();
    private readonly Stopwatch _solutionTimer = new();
    private readonly Type _taskFunctionType = taskFunctionType;

    // Not excluded solutions.
    private readonly List<Solution> _active = new();

    private long _round;
    private int _roundsInBlock;

    public void Add(string functionName)
    {
        var methodInfo = _taskFunctionType.GetMethod(functionName, BindingFlags.Public
                                                                   | BindingFlags.NonPublic
                                                                   | BindingFlags.Static);

        Solution solution = new(methodInfo);
        _solutions.Add(solution);
        _active.Add(solution);
    }

    public void Clear()
    {
        _solutions.Clear();
        _active.Clear();
        _round = 0;
        _roundsInBlock = 0;
    }

    public int GetResult(object[] solutionParams)
    {
        var count = _active.Count;

        // Every solution takes every place in the order, in both directions, to have equal conditions.
        var first = (int)(_round % count);
        var step = _round / count % 2 == 0 ? 1 : count - 1;

        for (var i = 0; i < count; ++i)
        {
            var solution = _active[(first + i * step) % count];

            _solutionTimer.Restart();
            var result = (int)solution.Function.Invoke(null, solutionParams);
            _solutionTimer.Stop();

            solution.SetResult(result, _solutionTimer.Elapsed);
        }

        ++_round;

        var commonResult = count > 1 ? GetCommonResult() : _active[0].Result;

        Analyze();

        return commonResult;
    }

    private void Analyze()
    {
        if (_round == WARM_UP_ROUNDS)
        {
            _active.ForEach(s => s.ResetTime());
            return;
        }

        foreach (var solution in _active)
        {
            if (solution.IsInterrupted(INTERRUPTION_RATIO))
            {
                return;
            }
        }

        _active.ForEach(s => s.AddTime());

        if (_round < WARM_UP_ROUNDS || _active.Count < 2 || ++_roundsInBlock < ROUNDS_IN_BLOCK)
        {
            return;
        }

        _roundsInBlock = 0;
        _active.ForEach(s => s.CompleteBlock());

        var blocks = _active[0].Blocks.Count;
        if (blocks >= MIN_BLOCKS_TO_EXCLUDE && blocks % BLOCKS_BETWEEN_CHECKS == 0)
        {
            ExcludeSlow(blocks >= MAX_BLOCKS);
        }
    }

    private void ExcludeSlow(bool isLastCheck)
    {
        var best = _active.MinBy(s => s.Blocks.Average());

        foreach (var solution in _active)
        {
            solution.IsExcluded = solution != best && (isLastCheck || IsSlower(solution, best));
        }

        _active.RemoveAll(s => s.IsExcluded);
    }

    // The paired test: the solutions are compared on the same rounds.
    private static bool IsSlower(Solution solution, Solution best)
    {
        var differences = solution.Blocks.Zip(best.Blocks, (a, b) => a - b).ToList();
        var average = differences.Average();
        var variance = differences.Sum(d => (d - average) * (d - average)) / (differences.Count - 1);

        return average > SIGNIFICANCE * Math.Sqrt(variance / differences.Count);
    }

    private int GetCommonResult()
    {
        // Excluded solutions are not executed, they keep the results of some old round.
        var solutions = _active;
        var targetOutputs = solutions.Select(s => s.Result).ToList();

        if (targetOutputs.All(t => t == targetOutputs[0])) // All the same.
        {
            return targetOutputs[0];
        }

        var maxCount = 0;
        var commonTargetOutput = -1;

        for (var i = 0; i < solutions.Count; ++i)
        {
            var solution = solutions[i];
            var targetOutput = solution.Result;

            var count = targetOutputs.Count(t => t == targetOutput);
            if (count >  maxCount)
            {
                maxCount = count;
                commonTargetOutput = targetOutput;
            }
        }

        for (var i = 0; i < solutions.Count; ++i)
        {
            var solution = solutions[i];
            var targetOutput = solution.Result;

            if (targetOutput != commonTargetOutput)
            {
                solution.AddError(targetOutput, commonTargetOutput);
            }
        }

        return commonTargetOutput;
    }

    public SolutionsData GetSolutionsData(IList<Solution> solutions)
    {
        return new SolutionsData(solutions);
    }
}

public class Solution
{
    public readonly MethodInfo Function;
    public string Name => Function.Name;

    public int Result { get; private set; }
    public double ExecutionMicroseconds { get; private set; }

    public long ErrorsCount => _errorsCount;

    public double MinTime { get; internal set; }
    public double LastTime => ExecutionMicroseconds;
    public double AverageTime { get; internal set; }

    public bool IsExcluded;

    // Average times of the blocks of rounds. The blocks of all not excluded solutions consist of the same rounds.
    public readonly List<double> Blocks = new();

    private long _timesCount;
    private double _blockTime;
    private int _blockTimesCount;

    private int _errorsCount;

    public Solution(MethodInfo method)
    {
        Function = method;
    }

    public void SetResult(int result, TimeSpan executionTime)
    {
        Result = result;
        ExecutionMicroseconds = executionTime.TotalMicroseconds;
    }

    public bool IsInterrupted(double ratio) => _timesCount > 0 && MinTime > 0 && LastTime > MinTime * ratio;

    // Takes the last execution time into account.
    public void AddTime()
    {
        MinTime = _timesCount == 0 ? LastTime : MathX.Min(MinTime, LastTime);

        ++_timesCount;
        AverageTime += (LastTime - AverageTime) / _timesCount;

        _blockTime += LastTime;
        ++_blockTimesCount;
    }

    public void CompleteBlock()
    {
        Blocks.Add(_blockTime / _blockTimesCount);
        _blockTime = 0;
        _blockTimesCount = 0;
    }

    public void AddError(int targetOutput, int commonTargetOutput)
    {
        ++_errorsCount;
    }

    public void ResetTime()
    {
        _timesCount = 0;
        AverageTime = 0;
        _blockTime = 0;
        _blockTimesCount = 0;
        Blocks.Clear();
    }
}

public class SolutionData
{
    public string Name { get; private set; }
    public string MinTime { get; private set; }
    public string LastTime { get; private set; }
    public string AverageTime { get; private set; }
    public long ErrorsCount { get; private set; }
    public long Rating { get; private set; }
    public bool IsExcluded { get; private set; }

    public SolutionData(Solution solution, long rating)
    {
        Name = solution.Name;
        MinTime = Converter.DoubleToText(solution.MinTime, solution.MinTime < 10 ? "F3" : "F0");
        LastTime = Converter.DoubleToText(solution.LastTime, solution.LastTime < 10 ? "F3" : "F0");
        AverageTime = Converter.DoubleToText(solution.AverageTime, solution.AverageTime < 10 ? "F3" : "F0");
        ErrorsCount = solution.ErrorsCount;
        Rating = rating;
        IsExcluded = solution.IsExcluded;
    }
}

public class SolutionsData
{
    public IList<SolutionData> Solutions => _solutionsData;

    private readonly List<SolutionData> _solutionsData = new();

    public SolutionsData(IList<Solution> solutions)
    {
        // The rating is the place by the average time, excluded solutions are always after the active ones.
        var rating = 0;

        foreach (var solution in solutions.OrderBy(s => s.IsExcluded).ThenBy(s => s.AverageTime))
        {
            _solutionsData.Add(new SolutionData(solution, ++rating));
        }
    }
}