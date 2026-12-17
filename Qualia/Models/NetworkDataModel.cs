using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Windows.Media;
using Qualia.Controls.Presenter;
using Qualia.Tools;
using Qualia.Tools.Functions;

namespace Qualia.Models;

public sealed unsafe class NetworkDataModel : ListXNode<NetworkDataModel>
{
    public readonly long VisualId;
    public readonly ListX<LayerDataModel> Layers;
    public int TargetOutputNeuronId;
    public List<string> OutputClasses;

    public bool IsEnabled;

    public Color Color;
    public double LearningRate;
    public RandomizeFunction RandomizeMode;
    public double RandomizerParam;
    public double InputInitial0;
    public double InputInitial1;
    public bool IsAdjustFirstLayerWeights;

    public CostFunction CostFunction;
    public BackPropagationStrategy BackPropagationStrategy;
    public Optimizer Optimizer;

    // Adam: AdamBeta1 ^ step and AdamBeta2 ^ step, for the bias correction.
    private double _adamBeta1Power = 1;
    private double _adamBeta2Power = 1;

    public Statistics Statistics;
    public PlotterStatistics PlotterStatistics;
    public ErrorMatrix ErrorMatrix;

    private NetworkDataModel _copy;

    // The sums of a layer are calculated by columns if a row of the weights is not longer than this.
    private const int MAX_STRIDE_FOR_COLUMNS = 32;

    // The size of a block of the weights in BackPropagation: 16 KB.
    private const int WEIGHTS_IN_BLOCK = 2048;
    private const int MIN_ROWS_IN_BLOCK = 4;

    public NetworkDataModel(long visualId, IReadOnlyList<int> layersSizes)
    {
        VisualId = visualId;
        Layers = new ListX<LayerDataModel>(layersSizes.Count);
        Qualia.Tools.Range.For(layersSizes.Count, i => CreateLayer(layersSizes[i], i < layersSizes.Count - 1 ? layersSizes[i + 1] : 0));
    }

    public void SetCopy(NetworkDataModel networkModelCopy)
    {
        _copy = networkModelCopy;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public NeuronDataModel GetMaxActivatedOutputNeuron()
    {
        var maxNeuron = Layers.Last.Neurons.First;
        var neuron = maxNeuron;

        while (neuron != null)
        {
            if (neuron.Activation > maxNeuron.Activation)
            {
                maxNeuron = neuron;
            }

            neuron = neuron.Next;
        };

        return maxNeuron;
    }

    public void ActivateFirstLayer()
    {
        Layers.First.Neurons.ForEach(neuron => neuron.Activation = InputInitial1);
        RandomizeMode.Do(this, RandomizerParam);
    }

    public void DeactivateFirstLayer()
    {
        Layers.First.Neurons.ForEach(neuron => neuron.Activation = InputInitial0);
    }

    public void ActivateNetwork()
    {
        Layers.ForEach(layer => layer.Neurons.ForEach(neuron => neuron.Activation = InputInitial1));
        RandomizeMode.Do(this, RandomizerParam);
    }

    // For every next layer neuron j: X[j] = sum of (a[i] * w[i, j]) over the neurons i of the layer with a[i] > 0.
    // Inactive neurons are skipped at once.
    public unsafe void FeedForward()
    {
        var layer = Layers.First;
        var lastLayer = Layers.Last;

        while (layer != lastLayer)
        {
            var nextLayer = layer.Next;
            var activations = layer.Activations;
            var sums = nextLayer.X;

            if (!layer.IsActiveNeuronsReady)
            {
                layer.ActiveNeuronsCount = FindPositive(activations, layer.ActiveNeurons, out layer.IsActiveNeuronsAllNonZero);
            }

            layer.IsActiveNeuronsReady = false;

            CalculateSums(layer.Weights, layer.WeightsStride, activations, layer.ActiveNeurons, layer.ActiveNeuronsCount, layer.NextSums);
            Array.Copy(layer.NextSums, sums, sums.Length);

            var nextNeurons = nextLayer.Neurons.Items;
            var nextActivations = nextLayer.Activations;

            if (nextLayer == lastLayer && CostFunction is { IsSoftmaxOutput: true })
            {
                Softmax(sums, nextActivations);
            }
            else if (GetCommonActivationFunction(nextNeurons) is { } function && function.DoLayer != null)
            {
                function.DoLayer(sums, nextActivations);
            }
            else
            {
                for (var j = 0; j < nextNeurons.Length; ++j)
                {
                    var neuron = nextNeurons[j];
                    nextActivations[j] = neuron.ActivationFunction.Do(sums[j], neuron.ActivationFunctionParam);
                }
            }

            layer = nextLayer;
        }
    }

    // Returns the activation function of the neurons if it is the same for all of them, or null.
    private static ActivationFunction GetCommonActivationFunction(NeuronDataModel[] neurons)
    {
        var function = neurons[0].ActivationFunction;
        for (var i = 1; i < neurons.Length; ++i)
        {
            if (neurons[i].ActivationFunction != function)
            {
                return null;
            }
        }

        return function;
    }

    public unsafe void BackPropagation()
    {
        var lastLayer = Layers.Last;
        var neurons = lastLayer.Neurons.Items;
        var x = lastLayer.X;
        var activations = lastLayer.Activations;
        var errors = lastLayer.Errors;

        if (CostFunction.IsSoftmaxOutput)
        {
            // Softmax with cross entropy: the derivative by the sum is already the error.
            for (var j = 0; j < neurons.Length; ++j)
            {
                errors[j] = CostFunction.Derivative(this, neurons[j]);
            }
        }
        else
        {
            for (var j = 0; j < neurons.Length; ++j)
            {
                var neuron = neurons[j];
                errors[j] = CostFunction.Derivative(this, neuron) * neuron.ActivationFunction.Derivative(x[j], activations[j], neuron.ActivationFunctionParam);
            }
        }

        var layer = lastLayer;
        var finalLayer = IsAdjustFirstLayerWeights ? Layers.First : Layers.First.Next;
        var learningRate = LearningRate;

        var optimizer = Optimizer?.Kind ?? OptimizerKind.Sgd;
        double adamCorrection1 = 0, adamCorrection2 = 0;
        if (optimizer == OptimizerKind.Adam)
        {
            _adamBeta1Power *= Optimizer.AdamBeta1;
            _adamBeta2Power *= Optimizer.AdamBeta2;
            adamCorrection1 = 1 / (1 - _adamBeta1Power);
            adamCorrection2 = 1 / (1 - _adamBeta2Power);
        }

        while (layer != finalLayer)
        {
            var prevLayer = layer.Previous;

            errors = layer.Errors;
            var stride = prevLayer.WeightsStride;

            var prevNeurons = prevLayer.Neurons.Items;
            var prevX = prevLayer.X;
            var prevActivations = prevLayer.Activations;
            var prevErrors = prevLayer.Errors;
            var weights = prevLayer.Weights;

            // Only the neurons with a non-zero activation take part.
            var active = prevLayer.ActiveNeurons;
            var activeCount = prevLayer.IsActiveNeuronsAllNonZero ? prevLayer.ActiveNeuronsCount : FindNonZero(prevActivations, active);

            // The errors of the next layer with the padding, which is always zero.
            var rowErrors = prevLayer.NextErrors;
            Array.Copy(errors, rowErrors, errors.Length);

            // The errors of the final layer are not needed: no weights before it are updated.
            var isErrorsNeeded = prevLayer != finalLayer;
            var derivatives = prevLayer.Derivatives;
            if (isErrorsNeeded)
            {
                CalculateDerivatives(prevNeurons, prevX, prevActivations, active.AsSpan(0, activeCount), derivatives);
            }

            double[] moments1 = null, moments2 = null;
            if (optimizer != OptimizerKind.Sgd)
            {
                moments1 = prevLayer.Moments1 ??= new double[weights.Length];
            }

            if (optimizer == OptimizerKind.Adam)
            {
                moments2 = prevLayer.Moments2 ??= new double[weights.Length];
            }

            // The rows of the weights are processed by blocks, so in the second step they are still in the fastest cache.
            var blockSize = Math.Max(MIN_ROWS_IN_BLOCK, WEIGHTS_IN_BLOCK / stride);

            for (var start = 0; start < activeCount; start += blockSize)
            {
                var rows = active.AsSpan(start, Math.Min(blockSize, activeCount - start));

                // You can swap these two steps and see what happens.
                // Experiment: DotsCount 784_21_21_21.

                // 1. The errors of the previous layer, with the weights before the update.
                if (isErrorsNeeded)
                {
                    CalculateErrors(rowErrors, weights, stride, prevErrors, rows, derivatives);
                }

                // 2. The weights update.
                switch (optimizer)
                {
                    case OptimizerKind.Momentum:
                        foreach (var i in rows)
                        {
                            UpdateWeightsMomentum(new Span<double>(weights, i * stride, stride), new Span<double>(moments1, i * stride, stride), rowErrors, prevActivations[i], learningRate);
                        }

                        break;
                    case OptimizerKind.Adam:
                        foreach (var i in rows)
                        {
                            UpdateWeightsAdam(new Span<double>(weights, i * stride, stride), new Span<double>(moments1, i * stride, stride), new Span<double>(moments2, i * stride, stride),
                                rowErrors, prevActivations[i], learningRate, adamCorrection1, adamCorrection2);
                        }

                        break;
                    default:
                        UpdateWeights(weights, stride, prevActivations, rows, rowErrors, learningRate);
                        break;
                }
            }

            Array.Clear(errors);
            layer = prevLayer;
        }
    }

    // derivatives[i] = the activation function derivative, for every active neuron i.
    private static void CalculateDerivatives(NeuronDataModel[] neurons, double[] x, double[] activations, ReadOnlySpan<int> active, double[] derivatives)
    {
        if (GetCommonActivationFunction(neurons) is { } function && function.LayerDerivative != null)
        {
            function.LayerDerivative(activations, derivatives);
            return;
        }

        foreach (var i in active)
        {
            var neuron = neurons[i];
            derivatives[i] = neuron.ActivationFunction.Derivative(x[i], activations[i], neuron.ActivationFunctionParam);
        }
    }

    // prevErrors[i] = derivatives[i] * sum of (errors[j] * w[i, j]), for every row i.
    // Four rows are processed at once to run their chains of additions in parallel.
    private static void CalculateErrors(double[] errors, double[] weights, int stride, double[] prevErrors, ReadOnlySpan<int> rows, double[] derivatives)
    {
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);
        ref var w = ref MemoryMarshal.GetArrayDataReference(weights);

        var k = 0;
        for (; k + 4 <= rows.Length; k += 4)
        {
            int i0 = rows[k], i1 = rows[k + 1], i2 = rows[k + 2], i3 = rows[k + 3];

            ref var w0 = ref Unsafe.Add(ref w, i0 * stride);
            ref var w1 = ref Unsafe.Add(ref w, i1 * stride);
            ref var w2 = ref Unsafe.Add(ref w, i2 * stride);
            ref var w3 = ref Unsafe.Add(ref w, i3 * stride);

            Vector<double> s0 = default, s1 = default, s2 = default, s3 = default;

            for (var j = 0; j < stride; j += Vector<double>.Count)
            {
                var error = Vector.LoadUnsafe(ref e, (nuint)j);
                s0 = Vector.MultiplyAddEstimate(error, Vector.LoadUnsafe(ref w0, (nuint)j), s0);
                s1 = Vector.MultiplyAddEstimate(error, Vector.LoadUnsafe(ref w1, (nuint)j), s1);
                s2 = Vector.MultiplyAddEstimate(error, Vector.LoadUnsafe(ref w2, (nuint)j), s2);
                s3 = Vector.MultiplyAddEstimate(error, Vector.LoadUnsafe(ref w3, (nuint)j), s3);
            }

            prevErrors[i0] = Vector.Sum(s0) * derivatives[i0];
            prevErrors[i1] = Vector.Sum(s1) * derivatives[i1];
            prevErrors[i2] = Vector.Sum(s2) * derivatives[i2];
            prevErrors[i3] = Vector.Sum(s3) * derivatives[i3];
        }

        for (; k < rows.Length; ++k)
        {
            var i = rows[k];
            ref var row = ref Unsafe.Add(ref w, i * stride);

            Vector<double> sum = default;
            for (var j = 0; j < stride; j += Vector<double>.Count)
            {
                sum = Vector.MultiplyAddEstimate(Vector.LoadUnsafe(ref e, (nuint)j), Vector.LoadUnsafe(ref row, (nuint)j), sum);
            }

            prevErrors[i] = Vector.Sum(sum) * derivatives[i];
        }
    }

    // For every mask of four values: the positions of the set bits, moved to the beginning.
    private static readonly Vector128<int>[] s_maskPositions = CreateMaskPositions();

    private static Vector128<int>[] CreateMaskPositions()
    {
        var result = new Vector128<int>[16];
        for (var mask = 0; mask < result.Length; ++mask)
        {
            var count = 0;
            for (var bit = 0; bit < 4; ++bit)
            {
                if ((mask & (1 << bit)) != 0)
                {
                    result[mask] = result[mask].WithElement(count++, bit);
                }
            }
        }

        return result;
    }

    // Writes the indexes of the values > 0 to indexes, returns their count.
    // isAllNonZero is true if there are no other non-zero values.
    // There is no branch for a value: it would be mispredicted too often.
    private static int FindPositive(double[] values, int[] indexes, out bool isAllNonZero)
    {
        var count = 0;
        var i = 0;
        uint others = 0;

        if (Vector256.IsHardwareAccelerated)
        {
            ref var v = ref MemoryMarshal.GetArrayDataReference(values);
            ref var ind = ref MemoryMarshal.GetArrayDataReference(indexes);
            ref var positions = ref MemoryMarshal.GetArrayDataReference(s_maskPositions);

            for (; i <= values.Length - 4; i += 4)
            {
                var vector = Vector256.LoadUnsafe(ref v, (nuint)i);
                var positive = Vector256.GreaterThan(vector, Vector256<double>.Zero).ExtractMostSignificantBits();
                var zero = Vector256.Equals(vector, Vector256<double>.Zero).ExtractMostSignificantBits();
                others |= ~(positive | zero) & 0b1111;

                // Four indexes are always written: count <= i, so they are inside the array.
                (Unsafe.Add(ref positions, positive) + Vector128.Create(i)).StoreUnsafe(ref ind, (nuint)count);
                count += BitOperations.PopCount(positive);
            }
        }

        for (; i < values.Length; ++i)
        {
            if (values[i] > 0)
            {
                indexes[count++] = i;
            }
            else if (values[i] != 0)
            {
                others = 1;
            }
        }

        isAllNonZero = others == 0;
        return count;
    }

    // Writes the indexes of the values != 0 to indexes, returns their count.
    private static int FindNonZero(double[] values, int[] indexes)
    {
        var count = 0;
        var i = 0;

        if (Vector.IsHardwareAccelerated)
        {
            ref var v = ref MemoryMarshal.GetArrayDataReference(values);
            var last = values.Length - Vector<double>.Count;

            for (; i <= last; i += Vector<double>.Count)
            {
                if (Vector.EqualsAll(Vector.LoadUnsafe(ref v, (nuint)i), Vector<double>.Zero))
                {
                    continue;
                }

                for (var k = i; k < i + Vector<double>.Count; ++k)
                {
                    if (values[k] != 0)
                    {
                        indexes[count++] = k;
                    }
                }
            }
        }

        for (; i < values.Length; ++i)
        {
            if (values[i] != 0)
            {
                indexes[count++] = i;
            }
        }

        return count;
    }

    // sums[j] = sum of (activations[i] * weights[i, j]) over the active neurons i. The sums are padded as a row of the weights.
    private static void CalculateSums(double[] weights, int stride, double[] activations, int[] active, int activeCount, double[] sums)
    {
        if (stride <= MAX_STRIDE_FOR_COLUMNS)
        {
            CalculateSumsByColumns(weights, stride, activations, active, activeCount, sums);
        }
        else
        {
            CalculateSumsByRows(weights, stride, activations, active, activeCount, sums);
        }
    }

    // For short rows: the sums are calculated by blocks of columns and stay in the registers until a block is finished.
    // Every sum is split into several parts to run more chains of additions in parallel.
    private static void CalculateSumsByColumns(double[] weights, int stride, double[] activations, int[] active, int activeCount, double[] sums)
    {
        var size = Vector<double>.Count;
        ref var w = ref MemoryMarshal.GetArrayDataReference(weights);
        ref var s = ref MemoryMarshal.GetArrayDataReference(sums);

        var j = 0;
        for (; j <= stride - 4 * size; j += 4 * size)
        {
            Vector<double> s0 = default, s1 = default, s2 = default, s3 = default;
            Vector<double> t0 = default, t1 = default, t2 = default, t3 = default;

            var k = 0;
            for (; k + 2 <= activeCount; k += 2)
            {
                int i0 = active[k], i1 = active[k + 1];
                Vector<double> a0 = new(activations[i0]), a1 = new(activations[i1]);
                ref var w0 = ref Unsafe.Add(ref w, i0 * stride + j);
                ref var w1 = ref Unsafe.Add(ref w, i1 * stride + j);

                s0 = Vector.MultiplyAddEstimate(a0, Vector.LoadUnsafe(ref w0), s0);
                s1 = Vector.MultiplyAddEstimate(a0, Vector.LoadUnsafe(ref w0, (nuint)size), s1);
                s2 = Vector.MultiplyAddEstimate(a0, Vector.LoadUnsafe(ref w0, (nuint)(2 * size)), s2);
                s3 = Vector.MultiplyAddEstimate(a0, Vector.LoadUnsafe(ref w0, (nuint)(3 * size)), s3);
                t0 = Vector.MultiplyAddEstimate(a1, Vector.LoadUnsafe(ref w1), t0);
                t1 = Vector.MultiplyAddEstimate(a1, Vector.LoadUnsafe(ref w1, (nuint)size), t1);
                t2 = Vector.MultiplyAddEstimate(a1, Vector.LoadUnsafe(ref w1, (nuint)(2 * size)), t2);
                t3 = Vector.MultiplyAddEstimate(a1, Vector.LoadUnsafe(ref w1, (nuint)(3 * size)), t3);
            }

            if (k < activeCount)
            {
                var i = active[k];
                Vector<double> a = new(activations[i]);
                ref var row = ref Unsafe.Add(ref w, i * stride + j);

                s0 = Vector.MultiplyAddEstimate(a, Vector.LoadUnsafe(ref row), s0);
                s1 = Vector.MultiplyAddEstimate(a, Vector.LoadUnsafe(ref row, (nuint)size), s1);
                s2 = Vector.MultiplyAddEstimate(a, Vector.LoadUnsafe(ref row, (nuint)(2 * size)), s2);
                s3 = Vector.MultiplyAddEstimate(a, Vector.LoadUnsafe(ref row, (nuint)(3 * size)), s3);
            }

            (s0 + t0).StoreUnsafe(ref s, (nuint)j);
            (s1 + t1).StoreUnsafe(ref s, (nuint)(j + size));
            (s2 + t2).StoreUnsafe(ref s, (nuint)(j + 2 * size));
            (s3 + t3).StoreUnsafe(ref s, (nuint)(j + 3 * size));
        }

        for (; j < stride; j += size)
        {
            Vector<double> s0 = default, s1 = default, s2 = default, s3 = default;

            var k = 0;
            for (; k + 4 <= activeCount; k += 4)
            {
                int i0 = active[k], i1 = active[k + 1], i2 = active[k + 2], i3 = active[k + 3];
                s0 = Vector.MultiplyAddEstimate(new(activations[i0]), Vector.LoadUnsafe(ref Unsafe.Add(ref w, i0 * stride + j)), s0);
                s1 = Vector.MultiplyAddEstimate(new(activations[i1]), Vector.LoadUnsafe(ref Unsafe.Add(ref w, i1 * stride + j)), s1);
                s2 = Vector.MultiplyAddEstimate(new(activations[i2]), Vector.LoadUnsafe(ref Unsafe.Add(ref w, i2 * stride + j)), s2);
                s3 = Vector.MultiplyAddEstimate(new(activations[i3]), Vector.LoadUnsafe(ref Unsafe.Add(ref w, i3 * stride + j)), s3);
            }

            for (; k < activeCount; ++k)
            {
                var i = active[k];
                s0 = Vector.MultiplyAddEstimate(new(activations[i]), Vector.LoadUnsafe(ref Unsafe.Add(ref w, i * stride + j)), s0);
            }

            (s0 + s1 + s2 + s3).StoreUnsafe(ref s, (nuint)j);
        }
    }

    // For long rows: the weights do not fit in the fastest cache, so they are read in the order they are stored, four rows at once.
    private static void CalculateSumsByRows(double[] weights, int stride, double[] activations, int[] active, int activeCount, double[] sums)
    {
        ref var w = ref MemoryMarshal.GetArrayDataReference(weights);
        ref var s = ref MemoryMarshal.GetArrayDataReference(sums);

        Array.Clear(sums);

        var k = 0;
        for (; k + 4 <= activeCount; k += 4)
        {
            int i0 = active[k], i1 = active[k + 1], i2 = active[k + 2], i3 = active[k + 3];
            Vector<double> a0 = new(activations[i0]), a1 = new(activations[i1]), a2 = new(activations[i2]), a3 = new(activations[i3]);

            ref var w0 = ref Unsafe.Add(ref w, i0 * stride);
            ref var w1 = ref Unsafe.Add(ref w, i1 * stride);
            ref var w2 = ref Unsafe.Add(ref w, i2 * stride);
            ref var w3 = ref Unsafe.Add(ref w, i3 * stride);

            for (var j = 0; j < stride; j += Vector<double>.Count)
            {
                var sum = Vector.LoadUnsafe(ref s, (nuint)j);
                sum = Vector.MultiplyAddEstimate(a0, Vector.LoadUnsafe(ref w0, (nuint)j), sum);
                sum = Vector.MultiplyAddEstimate(a1, Vector.LoadUnsafe(ref w1, (nuint)j), sum);
                sum = Vector.MultiplyAddEstimate(a2, Vector.LoadUnsafe(ref w2, (nuint)j), sum);
                sum = Vector.MultiplyAddEstimate(a3, Vector.LoadUnsafe(ref w3, (nuint)j), sum);
                sum.StoreUnsafe(ref s, (nuint)j);
            }
        }

        for (; k < activeCount; ++k)
        {
            var i = active[k];
            Vector<double> a = new(activations[i]);
            ref var row = ref Unsafe.Add(ref w, i * stride);

            for (var j = 0; j < stride; j += Vector<double>.Count)
            {
                Vector.MultiplyAddEstimate(a, Vector.LoadUnsafe(ref row, (nuint)j), Vector.LoadUnsafe(ref s, (nuint)j)).StoreUnsafe(ref s, (nuint)j);
            }
        }
    }

    // In the methods below all the rows have the same length: a whole number of vectors.

    // weights[i, j] += activations[i] * learningRate * errors[j], for every row i.
    private static void UpdateWeights(double[] weights, int stride, double[] activations, ReadOnlySpan<int> rows, double[] errors, double learningRate)
    {
        ref var w = ref MemoryMarshal.GetArrayDataReference(weights);
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);

        foreach (var i in rows)
        {
            Vector<double> rate = new(activations[i] * learningRate);
            ref var row = ref Unsafe.Add(ref w, i * stride);

            for (var j = 0; j < stride; j += Vector<double>.Count)
            {
                Vector.MultiplyAddEstimate(rate, Vector.LoadUnsafe(ref e, (nuint)j), Vector.LoadUnsafe(ref row, (nuint)j)).StoreUnsafe(ref row, (nuint)j);
            }
        }
    }

    // g = activation * errors[j]; velocities[j] = MomentumBeta * velocities[j] + g; weights[j] += learningRate * velocities[j]
    private static void UpdateWeightsMomentum(Span<double> weights, Span<double> velocities, double[] errors, double activation, double learningRate)
    {
        ref var w = ref MemoryMarshal.GetReference(weights);
        ref var u = ref MemoryMarshal.GetReference(velocities);
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);

        Vector<double> vActivation = new(activation);
        Vector<double> vLearningRate = new(learningRate);
        Vector<double> vBeta = new(Optimizer.MomentumBeta);

        for (var j = 0; j < weights.Length; j += Vector<double>.Count)
        {
            var vu = vBeta * Vector.LoadUnsafe(ref u, (nuint)j) + vActivation * Vector.LoadUnsafe(ref e, (nuint)j);
            vu.StoreUnsafe(ref u, (nuint)j);
            (Vector.LoadUnsafe(ref w, (nuint)j) + vLearningRate * vu).StoreUnsafe(ref w, (nuint)j);
        }
    }

    // g = activation * errors[j]; m = b1 * m + (1 - b1) * g; v = b2 * v + (1 - b2) * g^2;
    // weights[j] += learningRate * (m * correction1) / (sqrt(v * correction2) + epsilon)
    private static void UpdateWeightsAdam(Span<double> weights, Span<double> m, Span<double> v, double[] errors, double activation,
        double learningRate, double correction1, double correction2)
    {
        const double b1 = Optimizer.AdamBeta1;
        const double b2 = Optimizer.AdamBeta2;

        ref var w = ref MemoryMarshal.GetReference(weights);
        ref var rm = ref MemoryMarshal.GetReference(m);
        ref var rv = ref MemoryMarshal.GetReference(v);
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);

        Vector<double> vActivation = new(activation);
        Vector<double> vStep = new(learningRate * correction1);
        Vector<double> vCorrection2 = new(correction2);
        Vector<double> vEpsilon = new(Optimizer.AdamEpsilon);
        Vector<double> vB1 = new(b1), vB1c = new(1 - b1), vB2 = new(b2), vB2c = new(1 - b2);

        for (var j = 0; j < weights.Length; j += Vector<double>.Count)
        {
            var g = vActivation * Vector.LoadUnsafe(ref e, (nuint)j);
            var vm = vB1 * Vector.LoadUnsafe(ref rm, (nuint)j) + vB1c * g;
            var vv = vB2 * Vector.LoadUnsafe(ref rv, (nuint)j) + vB2c * g * g;
            vm.StoreUnsafe(ref rm, (nuint)j);
            vv.StoreUnsafe(ref rv, (nuint)j);
            (Vector.LoadUnsafe(ref w, (nuint)j) + vStep * vm / (Vector.SquareRoot(vv * vCorrection2) + vEpsilon)).StoreUnsafe(ref w, (nuint)j);
        }
    }

    // activations = softmax(sums), with the max subtracted for the numeric stability.
    private static void Softmax(double[] sums, double[] activations)
    {
        var max = double.NegativeInfinity;
        for (var j = 0; j < sums.Length; ++j)
        {
            max = Math.Max(max, sums[j]);
        }

        for (var j = 0; j < sums.Length; ++j)
        {
            activations[j] = sums[j] - max;
        }

        ActivationFunction.Exp(activations, activations);

        double total = 0;
        for (var j = 0; j < activations.Length; ++j)
        {
            total += activations[j];
        }

        for (var j = 0; j < sums.Length; ++j)
        {
            activations[j] /= total;
        }
    }

    public NetworkDataModel Merge(NetworkDataModel newNetwork)
    {
        newNetwork.PlotterStatistics = PlotterStatistics;

        var newLayer = newNetwork.Layers.First;
        while (newLayer != null)
        {
            var layer = Layers.Find(l => l.VisualId == newLayer.VisualId);
            if (layer != null)
            {
                var newNeuron = newLayer.Neurons.First;
                while (newNeuron != null)
                {
                    var neuron = layer.Neurons.Find(n => n.VisualId == newNeuron.VisualId);
                    var weightsCount = neuron?.Weights.Count ?? 0;
                    var newWeights = newNeuron.Weights;
                    for (var i = 0; i < newWeights.Count; ++i) // The index of a weight is its id.
                    {
                        newWeights[i].Weight = i < weightsCount ? neuron.Weights[i].Weight : 0; // 0 is the new neuron weight.
                    }

                    newNeuron = newNeuron.Next;
                }
            }

            newLayer = newLayer.Next;
        }

        return newNetwork;
    }

    public NetworkDataModel GetCopyToDraw()
    {
        var layer = Layers.First;
        var layerCopy = _copy.Layers.First;

        while (layer != null)
        {
            var neuron = layer.Neurons.First;
            var neuronCopy = layerCopy.Neurons.First;

            while (neuron != null)
            {
                neuronCopy.X = neuron.X;
                neuronCopy.Activation = neuron.Activation;

                if (layer.IsOutputLayer)
                {
                    neuronCopy.Label = neuron.Label;
                    neuronCopy.PositiveTargetValue = neuron.PositiveTargetValue;
                    neuronCopy.NegativeTargetValue = neuron.NegativeTargetValue;
                }

                if (neuron.Activation != 0 && layer != Layers.Last)
                {
                    var weight = neuron.Weights.First;
                    var weightCopy = neuronCopy.Weights.First;

                    while (weight != null)
                    {
                        weightCopy.Weight = weight.Weight;
                           
                        weight = weight.Next;
                        weightCopy = weightCopy.Next;
                    }
                }

                neuron = neuron.Next;
                neuronCopy = neuronCopy.Next;
            }

            layer = layer.Next;
            layerCopy = layerCopy.Next;
        }

        _copy.TargetOutputNeuronId = TargetOutputNeuronId;

        return _copy;
    }
    
    private void CreateLayer(int neuronCount, int weightsCount)
    {
        Layers.Add(new(Layers.Count, neuronCount, weightsCount));
    }
}