using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using Qualia.Controls.Task;
using Qualia.Models;
using Qualia.Tools.Managers;

namespace Qualia.Tools.Functions;

public interface ITaskControl : IConfigParam
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Control GetVisualControl();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int GetInputCount();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    List<string> GetOutputClasses();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void ApplyChanges();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool IsGridSnapAdjustmentAllowed();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int GetPointsRearrangeSnap();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void SetIsPreventRepetition(bool isPreventDataRepetition);
}

public unsafe class TaskFunction : BaseFunction<TaskFunction>
{
    public readonly delegate*<NetworkDataModel, DistributionFunction, double, void> Do;

    public readonly ITaskControl VisualControl;

    public DistributionFunction DistributionFunction;
    public double DistributionFunctionParam;

    private readonly TaskSolutions _solutions;

    public TaskFunction(delegate*<NetworkDataModel, DistributionFunction, double, void> doFunc, ITaskControl taskControl)
        : base(nameof(DotsCount))
    {
        Do = doFunc;
        VisualControl = taskControl;

        _solutions = new(VisualControl.GetType());
    }

    public TaskFunction SetInputDataFunction(DistributionFunction distributionFunction)
    {
        DistributionFunction = distributionFunction;     
        return this;
    }

    public SolutionsData GetSolutionsData()
    {
        return _solutions.GetSolutionsData(_solutions.Solutions);
    }

    public sealed class DotsCount : ITaskControl
    {
        public static readonly string Description = "Network counts red dots amount.";

        public static readonly TaskFunction Instance = new(&Do, new DotsCount());

        private static readonly DotsCountControl s_control = new();

        private static int _minDotsAmountToCount;
        private static int _maxDotsAmountToCount;

        private static bool _isPreventRepetition;
        private static int _prevTargetOutputNeuronId = -100;

        private static NeuronDataModel[] _activeNeurons;

        public Control GetVisualControl() => s_control;

        public int GetPointsRearrangeSnap() => 10;

        public bool IsGridSnapAdjustmentAllowed() => true;

        public void ApplyChanges()
        {
            _minDotsAmountToCount = s_control.MinDotsAmountToCount;
            _maxDotsAmountToCount = s_control.MaxDotsAmountToCount;

            if (_activeNeurons != null)
            {
                foreach (var neuron in _activeNeurons)
                {
                    if (neuron != null)
                    {
                        neuron.Target = neuron.NegativeTargetValue;
                    }
                }    
            }
            
            _activeNeurons = new NeuronDataModel[_maxDotsAmountToCount];
        }

        public void SetIsPreventRepetition(bool isPreventDataRepetition)
        {
            _isPreventRepetition = isPreventDataRepetition;
        }

        public void SetConfig(Config config)
        {
            s_control.SetConfig(config);
        }

        public void LoadConfig()
        {
            s_control.LoadConfig();
            ApplyChanges();
        }

        public int GetInputCount() => s_control.CommonDotsAmount;

        public void SaveConfig() => s_control.SaveConfig();

        public List<string> GetOutputClasses()
        {
            List<string> classes = new();
            for (var number = s_control.MinDotsAmountToCount; number <= s_control.MaxDotsAmountToCount; ++number)
            {
                classes.Add(Converter.IntToText(number));
            }

            return classes;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Do(NetworkDataModel network, DistributionFunction distributionFunction, double distributionFunctionParam)
        {
            int intNumber;
            int targetOutputNeuronId;
            var range = 1 + _maxDotsAmountToCount - _minDotsAmountToCount;

            do
            {
                var randNumber = distributionFunction.Do(distributionFunctionParam);
                randNumber = range * randNumber + _minDotsAmountToCount;

                intNumber = (int)randNumber;
                    
                if (intNumber < _minDotsAmountToCount)
                {
                    intNumber = _minDotsAmountToCount;
                }
                else if (intNumber > _maxDotsAmountToCount)
                {
                    intNumber = _maxDotsAmountToCount;
                }

                targetOutputNeuronId = intNumber - _minDotsAmountToCount;

                if (!_isPreventRepetition
                    || targetOutputNeuronId != _prevTargetOutputNeuronId
                    || _maxDotsAmountToCount == _minDotsAmountToCount)
                {
                    break;
                }
            }
            while (true);

            var neurons = network.Layers.Last.Neurons;
            if (_prevTargetOutputNeuronId > -1)
            {
                neurons[_prevTargetOutputNeuronId].Target = neurons[_prevTargetOutputNeuronId].NegativeTargetValue;
            }


            _prevTargetOutputNeuronId =
                network.TargetOutputNeuronId = targetOutputNeuronId;

            neurons = network.Layers.First.Neurons;
            var neuronsCount = neurons.Count;

            for (var i = 0; i < _activeNeurons.Length; ++i)
            {
                var activeNeuron = _activeNeurons[i];
                if (activeNeuron == null)
                {
                    continue;
                }

                activeNeuron.X =
                    activeNeuron.Activation = network.InputInitial0;
                _activeNeurons[i] = null;
            }

            NeuronDataModel neuron;

            while (intNumber > 0)
            {
                neuron = neurons[Rand.RandomFlat.Next(neuronsCount)];

                while (neuron.X == network.InputInitial1)
                {
                    neuron = neuron.Next ?? neurons.First;
                }

                neuron.X = 
                    neuron.Activation = network.InputInitial1;
                _activeNeurons[intNumber - 1] = neuron;
                --intNumber;
            }
                
            neuron = network.Layers.Last.Neurons[targetOutputNeuronId];
            neuron.Target = neuron.PositiveTargetValue;
        }

        public void RemoveFromConfig() => s_control.RemoveFromConfig();

        public bool IsValid() => s_control.IsValid();

        public void SetOnChangeEvent(ActionManager.ApplyActionDelegate onChanged) => s_control.SetOnChangeEvent(onChanged);

        public void InvalidateValue() => throw new InvalidOperationException("Task function cannot be invalidated.");
    }

    public sealed class CrossCount : ITaskControl
    {
        private static readonly int DIMENSION = Constants.SquareRootMNIST;

        public static readonly string Description = "Network counts a simple crosses amount on the field of points.";

        public static readonly TaskFunction Instance = new(&Do, new CrossCount());

        private static readonly CrossCountControl s_control = new();

        private static int _minCrossesAmountToCount;
        private static int _maxCrossesAmountToCount;
        private static int _noisePointsAmount;

        private static bool _isPreventRepetition;
        private static int _prevCrossesAmount = -1; // todo: is inited?

        private static byte[] s_array;
        private static byte[][] s_array2;
        private static object[] s_solutionParams;

        public Control GetVisualControl() => s_control;

        public int GetPointsRearrangeSnap() => DIMENSION;

        public bool IsGridSnapAdjustmentAllowed() => false;

        public void ApplyChanges()
        {
            _minCrossesAmountToCount = s_control.MinCrossesAmountToCount;
            _maxCrossesAmountToCount = s_control.MaxCrossesAmountToCount;
            _noisePointsAmount = s_control.NoisePointsAmount;

            Instance._solutions.Clear();
            Instance._solutions.Add(nameof(S1));
            Instance._solutions.Add(nameof(S2));
            Instance._solutions.Add(nameof(S3));
            Instance._solutions.Add(nameof(S4));
            Instance._solutions.Add(nameof(P1));
        }

        public CrossCount()
        {
            s_array = new byte[DIMENSION * DIMENSION];
            s_array2 = new byte[DIMENSION][];

            for (var i = 0; i < DIMENSION; ++i)
            {
                s_array2[i] = new byte[DIMENSION];
            }

            s_solutionParams = new object[] { s_array, s_array2 };
        }

        public void SetIsPreventRepetition(bool isPreventDataRepetition)
        {
            _isPreventRepetition = isPreventDataRepetition;
        }

        public void SetConfig(Config config)
        {
            s_control.SetConfig(config);
        }

        public void LoadConfig()
        {
            s_control.LoadConfig();
            ApplyChanges();
        }

        public int GetInputCount() => DIMENSION * DIMENSION;

        public void SaveConfig() => s_control.SaveConfig();

        public List<string> GetOutputClasses() //todo: add output classes '<' and '>'
        {
            List<string> classes = new();
            for (var number = s_control.MinCrossesAmountToCount; number <= s_control.MaxCrossesAmountToCount; ++number)
            {
                classes.Add(Converter.IntToText(number));
            }

            return classes;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Do(NetworkDataModel network, DistributionFunction distributionFunction, double distributionFunctionParam)
        {
            while (true)
            {
                var randNumber = distributionFunction.Do(distributionFunctionParam);

                randNumber = (1 + _maxCrossesAmountToCount - _minCrossesAmountToCount) * randNumber + _minCrossesAmountToCount;

                var intNumber = (int)randNumber;

                intNumber = (int)randNumber;

                if (intNumber < _minCrossesAmountToCount)
                {
                    intNumber = _minCrossesAmountToCount;
                }
                else if (intNumber > _maxCrossesAmountToCount)
                {
                    intNumber = _maxCrossesAmountToCount;
                }

                // The field is drawn in the array of points, then it is copied to the input layer.
                var points = s_array;
                Array.Clear(points);

                var number = intNumber;

                int ind;

                while (number > 0)
                {
                    var x = 1 + Rand.RandomFlat.Next(DIMENSION - 2);
                    var y = Rand.RandomFlat.Next(DIMENSION - 2);

                    ind = Rand.RandomFlat.Next(points.Length - DIMENSION * 2); // Exclude the last two lines.

                    var top = ind;
                    while (points[top] == 1)
                    {
                        top = top + 1 < points.Length ? top + 1 : 0;
                    }

                    points[top] = 1;
                    points[ind + DIMENSION] = 1; // center
                    points[ind + DIMENSION - 1] = 1; // left
                    points[ind + DIMENSION + 1] = 1; // right
                    points[ind + DIMENSION * 2] = 1; // bottom

                    --number;
                }

                for (ind = 0; ind < _noisePointsAmount; ++ind)
                {
                    points[Rand.RandomFlat.Next(points.Length)] = 1;
                    points[Rand.RandomFlat.Next(points.Length)] = 0;
                }

                for (var i = 0; i < DIMENSION; ++i)
                {
                    Array.Copy(s_array, i * DIMENSION, s_array2[i], 0, DIMENSION);
                }

                // It must be done before the solutions are executed: they may change the array.
                SetInput(network, points);

                var crossesAmount = Instance._solutions.GetResult(s_solutionParams);

                if (!_isPreventRepetition || crossesAmount != _prevCrossesAmount)
                {
                    _prevCrossesAmount = crossesAmount;

                    network.TargetOutputNeuronId = crossesAmount - _minCrossesAmountToCount;

                    var neuron = network.Layers.Last.Neurons.First;
                    while (neuron != null)
                    {
                        neuron.Target = (neuron.Id == network.TargetOutputNeuronId) ? neuron.PositiveTargetValue : neuron.NegativeTargetValue;
                        neuron = neuron.Next;
                    }

                    break;
                }
            }
        }

        private static void SetInput(NetworkDataModel network, byte[] points)
        {
            var x = network.Layers.First.X;
            Array.Fill(x, network.InputInitial0);

            // Only a few points are active, so the empty parts are skipped at once.
            for (var i = points.AsSpan().IndexOf((byte)1); i >= 0;)
            {
                x[i] = network.InputInitial1;

                var next = points.AsSpan(i + 1).IndexOf((byte)1);
                i = next < 0 ? -1 : i + 1 + next;
            }

            Array.Copy(x, network.Layers.First.Activations, x.Length);
        }

        private static unsafe int S1(byte[] array, byte[][] array2)
        {
            const int y_limit = Constants.SquareRootMNIST - 2;
            const int x_limit = Constants.SquareRootMNIST - 1;

            var count = 0;

            for (var y = 0; y < y_limit; ++y)
            {
                for (var x = 1; x < x_limit;)
                {
                    var top = x + y * Constants.SquareRootMNIST;
                    if (array[top] == 0) // top
                    {
                        x += 1;
                        continue;
                    }

                    if (y > 0 && array[top - Constants.SquareRootMNIST] == 1) // top-top
                    {
                        x += 2;
                        continue;
                    }

                    if (array[top + 1] == 1) // right-top
                    {
                        x += 3;
                        continue;
                    }

                    var right = (x + 1) + (y + 1) * Constants.SquareRootMNIST;
                    if (x < Constants.SquareRootMNIST - 2 && array[right + 1] == 1) // right-right
                    {
                        x += 2;
                        continue;
                    }

                    if (array[right] == 0) // right
                    {
                        x += 2;
                        continue;
                    }

                    var center = x + (y + 1) * Constants.SquareRootMNIST; // center
                    if (array[center] == 0)
                    {
                        x += 4;
                        continue;
                    }

                    var left = (x - 1) + (y + 1) * Constants.SquareRootMNIST; // left
                    if (array[left] == 0)
                    {
                        x += 4;
                        continue;
                    }

                    var bottom = x + (y + 2) * Constants.SquareRootMNIST; // bottom
                    if (array[bottom] == 0)
                    {
                        x += 4;
                        continue;
                    }

                    if (array[top - 1] == 1 // left-top
                        || array[bottom - 1] == 1 // left-bottom
                        || array[bottom + 1] == 1) // right-bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (x > 1 && array[left - 1] != 0) // left-left
                    {
                        x += 4;
                        continue;
                    }

                    if (y < Constants.SquareRootMNIST - 3 && array[bottom + Constants.SquareRootMNIST] != 0) // bottom-bottom
                    {
                        x += 4;
                        continue;
                    }

                    x += 4;

                    ++count;
                }
            }

            return count;
        }

        private static unsafe int S2(byte[] array, byte[][] array2)
        {
            const int y_limit = Constants.SquareRootMNIST - 2;
            const int x_limit = Constants.SquareRootMNIST - 1;

            var count = 0;

            for (var y = 0; y < y_limit; ++y)
            {
                for (var x = 1; x < x_limit;)
                {
                    var top = x + y * Constants.SquareRootMNIST;
                    if (array[top] == 0) // top
                    {
                        x += 1;
                        continue;
                    }

                    var right = top + Constants.SquareRootMNIST + 1;
                    if (array[right] == 0) // right
                    {
                        x += 3;
                        continue;
                    }

                    if (x < Constants.SquareRootMNIST - 2 && array[right + 1] == 1) // right-right
                    {
                        x += 2;
                        continue;
                    }

                    var center = top + Constants.SquareRootMNIST;
                    if (array[center] == 0) // center
                    {
                        x += 4;
                        continue;
                    }

                    var left = center - 1;
                    if (array[left] == 0) // left
                    {
                        x += 4;
                        continue;
                    }

                    var bottom = center + Constants.SquareRootMNIST;
                    if (array[bottom] == 0) // bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (array[top + 1] == 1) // right-top
                    {
                        x += 4;
                        continue;
                    }

                    if (y > 0 && array[top - Constants.SquareRootMNIST] == 1) // top-top
                    {
                        x += 4;
                        continue;
                    }

                    if (array[top - 1] == 1 // left-top
                        || array[bottom - 1] == 1 // left-bottom
                        || array[bottom + 1] == 1) // right-bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (x > 1 && array[left - 1] == 1) // left-left
                    {
                        x += 4;
                        continue;
                    }

                    if (y < 28 - 3 && array[bottom + Constants.SquareRootMNIST] == 1) // bottom-bottom
                    {
                        x += 4;
                        continue;
                    }

                    x += 4;

                    ++count;
                }
            }

            return count;
        }

        private static unsafe int S3(byte[] array, byte[][] array2)
        {
            const int y_limit = Constants.SquareRootMNIST - 2;
            const int x_limit = Constants.SquareRootMNIST - 1;

            var count = 0;

            for (var y = 0; y < y_limit; ++y)
            {
                for (var x = 1; x < x_limit;)
                {
                    if (array2[y][x] == 0) // top
                    {
                        x += 1;
                        continue;
                    }

                    if (array2[y + 1][x + 1] == 0) // right
                    {
                        x += 3;
                        continue;
                    }

                    if (array2[y + 1][x] == 0) // center
                    {
                        x += 2;
                        continue;
                    }

                    if (array2[y + 1][x - 1] == 0) // left
                    {
                        x += 4;
                        continue;
                    }

                    if (array2[y + 2][x] == 0) // bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (x < 28 - 2 && array2[y + 1][x + 2] == 1) // right-right
                    {
                        x += 5;
                        continue;
                    }

                    if (array2[y][x + 1] == 1) // right-top
                    {
                        x += 4;
                        continue;
                    }

                    if (y > 0 && array2[y - 1][x] == 1) // top-top
                    {
                        x += 4;
                        continue;
                    }

                    if (array2[y][x - 1] == 1 // left-top
                        || array2[y + 2][x - 1] == 1 // left-bottom
                        || array2[y + 2][x + 1] == 1) // right-bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (x > 1 && array2[y + 1][x - 2] == 1) // left-left
                    {
                        x += 4;
                        continue;
                    }

                    if (y < 28 - 3 && array2[y + 3][x] == 1) // bottom-bottom
                    {
                        x += 4;
                        continue;
                    }

                    x += 4;

                    ++count;
                }
            }

            return count;
        }

        private static unsafe int S4(byte[] array, byte[][] array2)
        {
            const int y_limit = Constants.SquareRootMNIST - 2;
            const int x_limit = Constants.SquareRootMNIST - 1;

            var count = 0;

            for (var y = 0; y < y_limit; ++y)
            {
                for (var x = 1; x < x_limit;)
                {
                    var top = x + y * Constants.SquareRootMNIST;
                    if (array[top] == 0) // top
                    {
                        x += 1;
                        continue;
                    }

                    if (array[top] > 1)
                    {
                        x += array[top]; //4;
                        array[top] = 1;

                        continue;
                    }

                    var right = top + Constants.SquareRootMNIST + 1;
                    if (array[right] == 0) // right
                    {
                        x += 3;
                        continue;
                    }

                    if (x < Constants.SquareRootMNIST - 2 && array[right + 1] == 1) // right-right
                    {
                        x += 2;
                        continue;
                    }

                    var center = top + Constants.SquareRootMNIST;
                    if (array[center] == 0) // center
                    {
                        x += 4;
                        continue;
                    }

                    var left = center - 1;
                    if (array[left] == 0) // left
                    {
                        x += 4;
                        continue;
                    }

                    var bottom = center + Constants.SquareRootMNIST;
                    if (array[bottom] == 0) // bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (array[top + 1] == 1) // right-top
                    {
                        x += 4;
                        continue;
                    }

                    if (y > 0 && array[top - Constants.SquareRootMNIST] == 1) // top-top
                    {
                        x += 4;
                        continue;
                    }

                    if (array[top - 1] == 1 // left-top
                        || array[bottom - 1] == 1 // left-bottom
                        || array[bottom + 1] == 1) // right-bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (x > 1 && array[left - 1] == 1) // left-left
                    {
                        x += 4;
                        continue;
                    }

                    if (y < 28 - 3 && array[bottom + Constants.SquareRootMNIST] == 1) // bottom-bottom
                    {
                        x += 4;
                        continue;
                    }

                    if (y < y_limit - 5 && x > 1 && x < x_limit - 2)
                    {
                        array[left] = 4;
                    }

                    x += 4;

                    ++count;
                }
            }

            return count;
        }

        private static int[] _mask = new int[Constants.SquareRootMNIST];
        static Func<int, int> BIT = n => 1 << n;

        private static unsafe int P1(byte[] array, byte[][] array2)
        {
            var result = 0;

            var mask = _mask;

            // Подготовка матрицы - столбеца mask[i].

            for (var y = 0; y < Constants.SquareRootMNIST; ++y)
            {
                mask[y] = 0;

                for (var x = 0; x < Constants.SquareRootMNIST; ++x)
                {
                    mask[y] <<= 1;
                    if (array[y * Constants.SquareRootMNIST + x] != 0)
                    {
                        mask[y] |= 1;
                    };
                }
            }

            var BIT_SIZE_1 = 1 << Constants.SquareRootMNIST - 1;
            var BIT_SIZE_2 = 1 << Constants.SquareRootMNIST - 2;

            int three;

            //Обработка первых трех строк матрицы (s == 0).

            three = mask[0] & mask[1] & mask[2];

            while (three != 0) // В очередных трех строках имеется хотя бы одна вертикальная тройка true.
            {
                // Выделение крайнего справа установленного бита.
                var bit_low = three & (0 - three);

                // На "краях" матрицы креста не может быть.
                if (bit_low > 1 && bit_low < BIT_SIZE_1)
                {
                    var three_bit_low = (bit_low << 1) | (bit_low >> 1);

                    // Верхние углы креста нулевые.
                    if ((mask[0] & three_bit_low) == 0)

                        // Нижние углы креста нулевые.
                        if ((mask[2] & three_bit_low) == 0)

                            // Снизу нет касания.
                            if ((mask[3] & bit_low) == 0)

                                // Справа нет касания.
                                if (bit_low == 2
                                    || (bit_low > 2
                                        && (mask[1] & (bit_low >> 2)) == 0))

                                    // Слева нет касания.
                                    if (bit_low == BIT_SIZE_2
                                        || (bit_low < BIT_SIZE_2
                                            && (mask[1] & (bit_low << 2)) == 0))

                                        // Есть горизонтальная часть креста из трех бит (mask[s+1] & bit_low заведомо == true).
                                        if ((mask[1] & three_bit_low) == three_bit_low)
                                        {
                                            result++;
                                        }
                }

                // Обнуление крайнего справа единичного бита.
                three &= three - 1;
            };

            // Обработка последних трех строк матрицы (s == SIZE-3).

            three = mask[Constants.SquareRootMNIST - 3] & mask[Constants.SquareRootMNIST - 2] & mask[Constants.SquareRootMNIST - 1];

            while (three != 0) // В очередных трех строках имеется хотя бы одна вертикальная тройка true.
            {
                // Выделение крайнего справа установленного бита.
                var bit_low = three & (0 - three);

                // На "краях" матрицы креста не может быть.
                if (bit_low > 1 && bit_low < BIT_SIZE_1)
                {
                    var three_bit_low = (bit_low << 1) | (bit_low >> 1);

                    // Верхние углы креста нулевые.
                    if ((mask[Constants.SquareRootMNIST - 3] & three_bit_low) == 0)

                        // Нижние углы креста нулевые.
                        if ((mask[Constants.SquareRootMNIST - 1] & three_bit_low) == 0)

                            // Сверху нет касания.
                            if ((mask[Constants.SquareRootMNIST - 4] & bit_low) == 0)

                                // Справа нет касания.
                                if (bit_low == 2
                                    || (bit_low > 2
                                        && (mask[Constants.SquareRootMNIST - 2] & (bit_low >> 2)) == 0))

                                    // Слева нет касания.
                                    if (bit_low == BIT_SIZE_2
                                        || (bit_low < BIT_SIZE_2
                                            && ((mask[Constants.SquareRootMNIST - 2] & (bit_low << 2)) == 0)))

                                        // Есть горизонтальная часть креста из трех бит (mask[s+1] & bit_low заведомо == true).
                                        if ((mask[Constants.SquareRootMNIST - 2] & three_bit_low) == three_bit_low)
                                        {
                                            result++;
                                        }
                }

                // Обнуление крайнего справа единичного бита.
                three &= three - 1;
            };

            //Обработка остальных строк матрицы.

            for (var s = 1; s < Constants.SquareRootMNIST - 3; ++s)
            {
                three = mask[s + 0] & mask[s + 1] & mask[s + 2];

                while (three != 0) // В очередных трех строках имеется хотя бы одна вертикальная тройка true.
                {
                    // Выделение крайнего справа установленного бита.
                    var bit_low = three & (0 - three);

                    // На "краях" матрицы креста не может быть.
                    if (bit_low > 1 && bit_low < BIT_SIZE_1)
                    {
                        var three_bit_low = (bit_low << 1) | (bit_low >> 1);

                        // Верхние углы креста нулевые.
                        if ((mask[s + 0] & three_bit_low) == 0)

                            // Нижние углы креста нулевые.
                            if ((mask[s + 2] & three_bit_low) == 0)

                                // Сверху нет касания.
                                if ((mask[s - 1] & bit_low) == 0)

                                    // Снизу нет касания.
                                    if ((mask[s + 3] & bit_low) == 0)

                                        //Справа нет касания.
                                        if (bit_low == 2
                                            || (bit_low > 2
                                                && ((mask[s + 1] & (bit_low >> 2)) == 0)))

                                            //Слева нет касания.
                                            if (bit_low == BIT_SIZE_2
                                                || (bit_low < BIT_SIZE_2
                                                    && ((mask[s + 1] & (bit_low << 2)) == 0)))

                                                // Есть горизонтальная часть креста из трех бит (mask[s+1] & bit_low заведомо == true).
                                                if ((mask[s + 1] & three_bit_low) == three_bit_low)
                                                {
                                                    result++;
                                                }
                    }

                    three &= three - 1; // Обнуление крайнего справа единичного бита.
                };
            }

            return result;
        }

        public void RemoveFromConfig() => s_control.RemoveFromConfig();

        public bool IsValid() => s_control.IsValid();

        public void SetOnChangeEvent(ActionManager.ApplyActionDelegate onChanged) => s_control.SetOnChangeEvent(onChanged);

        public void InvalidateValue() => throw new InvalidOperationException("Task function cannot be invalidated.");
    }


    public sealed class MNISTNumbers : ITaskControl
    {
        public static readonly string Description = "Network recognizes hand-written numbers.";

        public static readonly TaskFunction Instance = new(&Do, new MNISTNumbers());

        private static readonly MNISTControl s_control = new();

        // Input neuron activations by the pixel brightness. All the input neurons have the same activation function.
        private static readonly float[] s_activations = new float[256];
        private static bool s_isOnlyPixelsActive;
        private static double s_inputInitial1 = double.NaN;
        private static ActivationFunction s_activationFunction;
        private static double s_activationFunctionParam;

        private static int _minNumber;
        private static int _maxNumber;

        private static bool _isPreventRepetition;
        private static int _prevTargetOutputNeuronId = -1;

        public Control GetVisualControl() => s_control;

        public int GetPointsRearrangeSnap() => 28;

        public bool IsGridSnapAdjustmentAllowed() => false;

        public void ApplyChanges()
        {
            _minNumber = s_control.MinNumber;
            _maxNumber = s_control.MaxNumber;
        }

        public void SetIsPreventRepetition(bool isPreventDataRepetition)
        {
            _isPreventRepetition = isPreventDataRepetition;
        }

        public void SetConfig(Config config) => s_control.SetConfig(config);

        public void LoadConfig()
        {
            s_control.LoadConfig();
            ApplyChanges();
        }

        public void SaveConfig() => s_control.SaveConfig();

        public int GetInputCount() => 28 * 28;

        public List<string> GetOutputClasses()
        {
            List<string> classes = new();
            for (var number = s_control.MinNumber; number <= s_control.MaxNumber; ++number)
            {
                classes.Add(Converter.IntToText(number));
            }

            return classes;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Do(NetworkDataModel network, DistributionFunction distributionFunction, double distributionFunctionParam)
        {
            int intNumber;

            while (true)
            { 
                var randNumber = distributionFunction.Do(distributionFunctionParam);

                randNumber = (1 + _maxNumber - _minNumber) * randNumber + _minNumber;

                intNumber = (int)randNumber;

                if (intNumber < _minNumber)
                {
                    intNumber = _minNumber;
                }
                else if (intNumber > _maxNumber)
                {
                    intNumber = _maxNumber;
                }

                if (!_isPreventRepetition
                    || intNumber != _prevTargetOutputNeuronId
                    || _maxNumber == _minNumber)
                {
                    _prevTargetOutputNeuronId = network.TargetOutputNeuronId;
                    break;
                }
            }

            var rand = Rand.RandomFlat.NextDouble();

            var labels = s_control.Labels;
            var id = (int)(labels.Length * rand);
            while (labels[id] != intNumber)
            {
                ++id;
                if (id == labels.Length)
                {
                    id = 0;
                }
            }

            var inputLayer = network.Layers.First;
            RefreshActivations(network.InputInitial1, inputLayer.Neurons.First);

            SetInput(inputLayer, s_control.GetPixels(id));

            network.TargetOutputNeuronId = intNumber - _minNumber;

            var neuron = network.Layers.Last.Neurons.First;
            while (neuron != null)
            {
                neuron.Target = (neuron.Id == network.TargetOutputNeuronId) ? neuron.PositiveTargetValue : neuron.NegativeTargetValue;
                neuron = neuron.Next;
            }
        }

        private static void SetInput(LayerDataModel inputLayer, ReadOnlySpan<int> pixels)
        {
            var x = inputLayer.X;
            var activeNeurons = inputLayer.ActiveNeurons;
            var activations = s_activations;

            Array.Fill(x, activations[0]);

            for (var k = 0; k < pixels.Length; ++k)
            {
                var pixel = pixels[k];
                var i = pixel >> 8;
                x[i] = activations[pixel & 0xFF];
                activeNeurons[k] = i;
            }

            Array.Copy(x, inputLayer.Activations, x.Length);

            // If an input neuron is active only when its pixel is not empty, then the active neurons are already known.
            inputLayer.ActiveNeuronsCount = pixels.Length;
            inputLayer.IsActiveNeuronsAllNonZero = true;
            inputLayer.IsActiveNeuronsReady = s_isOnlyPixelsActive;
        }

        private static void RefreshActivations(double inputInitial1, NeuronDataModel neuron)
        {
            if (s_inputInitial1 == inputInitial1
                && s_activationFunction == neuron.ActivationFunction
                && s_activationFunctionParam == neuron.ActivationFunctionParam)
            {
                return;
            }

            s_inputInitial1 = inputInitial1;
            s_activationFunction = neuron.ActivationFunction;
            s_activationFunctionParam = neuron.ActivationFunctionParam;

            for (var i = 0; i < s_activations.Length; ++i)
            {
                s_activations[i] = (float)s_activationFunction.Do(inputInitial1 * i / 255, s_activationFunctionParam);
            }

            s_isOnlyPixelsActive = s_activations[0] == 0 && Array.TrueForAll(s_activations[1..], activation => activation > 0);
        }

        public void RemoveFromConfig() => s_control.RemoveFromConfig();

        public bool IsValid() => s_control.IsValid();

        public void SetOnChangeEvent(ActionManager.ApplyActionDelegate onChanged) => s_control.SetOnChangeEvent(onChanged);

        public void InvalidateValue() => throw new InvalidOperationException("Task function cannot be invalidated.");
    }
}