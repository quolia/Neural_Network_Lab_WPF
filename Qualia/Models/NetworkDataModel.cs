using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
    // The weights matrix is row-major by the layer neuron, so the sum is built row by row:
    // every active neuron adds its whole row of weights, inactive neurons are skipped at once.
    // The order of additions for every X[j] is the same as in a plain loop over i.
    public unsafe void FeedForward()
    {
        var layer = Layers.First;
        var lastLayer = Layers.Last;

        while (layer != lastLayer)
        {
            var nextLayer = layer.Next;
            var activations = layer.Activations;
            var weights = layer.Weights;
            var count = layer.WeightsPerNeuron;
            var sums = nextLayer.X;

            Array.Clear(sums);

            var active = layer.ActiveNeurons;
            var activeCount = FindPositive(activations, active);

            for (var k = 0; k < activeCount; ++k)
            {
                var i = active[k];
                MultiplyAdd(sums, new ReadOnlySpan<double>(weights, i * count, count), activations[i]);
            }

            var nextNeurons = nextLayer.Neurons.Items;
            var nextActivations = nextLayer.Activations;

            if (nextLayer == lastLayer && CostFunction is { IsSoftmaxOutput: true })
            {
                Softmax(sums, nextActivations);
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
            var count = errors.Length;

            var prevNeurons = prevLayer.Neurons.Items;
            var prevX = prevLayer.X;
            var prevActivations = prevLayer.Activations;
            var prevErrors = prevLayer.Errors;
            var weights = prevLayer.Weights;

            // Only the neurons with a non-zero activation take part.
            var active = prevLayer.ActiveNeurons;
            var activeCount = FindNonZero(prevActivations, active);

            // You can swap these two steps and see what happens.
            // Experiment: DotsCount 784_21_21_21.

            // 1. The errors of the previous layer, accumulated with the weights before the update,
            //    in the order of the layer neurons. Every neuron has its own chain of additions,
            //    so four neurons are processed at once to run the chains in parallel.
            //    The errors of the final layer are not needed: no weights before it are updated.
            if (prevLayer != finalLayer)
            {
                var derivatives = prevLayer.Derivatives;
                for (var k = 0; k < activeCount; ++k)
                {
                    var i = active[k];
                    var prevNeuron = prevNeurons[i];
                    derivatives[k] = prevNeuron.ActivationFunction.Derivative(prevX[i], prevActivations[i], prevNeuron.ActivationFunctionParam);
                }

                AccumulateErrors(errors, weights, prevErrors, active, derivatives, activeCount);
            }

            // 2. The weights update.
            switch (optimizer)
            {
                case OptimizerKind.Momentum:
                {
                    var velocities = prevLayer.Moments1 ??= new double[weights.Length];
                    for (var k = 0; k < activeCount; ++k)
                    {
                        var i = active[k];
                        UpdateWeightsMomentum(new Span<double>(weights, i * count, count), new Span<double>(velocities, i * count, count), errors, prevActivations[i], learningRate);
                    }

                    break;
                }
                case OptimizerKind.Adam:
                {
                    var m = prevLayer.Moments1 ??= new double[weights.Length];
                    var v = prevLayer.Moments2 ??= new double[weights.Length];
                    for (var k = 0; k < activeCount; ++k)
                    {
                        var i = active[k];
                        UpdateWeightsAdam(new Span<double>(weights, i * count, count), new Span<double>(m, i * count, count), new Span<double>(v, i * count, count),
                            errors, prevActivations[i], learningRate, adamCorrection1, adamCorrection2);
                    }

                    break;
                }
                default:
                    for (var k = 0; k < activeCount; ++k)
                    {
                        var i = active[k];
                        UpdateWeights(new Span<double>(weights, i * count, count), errors, prevActivations[i], learningRate);
                    }

                    break;
            }

            Array.Clear(errors);
            layer = prevLayer;
        }
    }

    // prevErrors[i] += errors[j] * w[i, j] * derivative[i], for j in order, for every active neuron i.
    private static void AccumulateErrors(double[] errors, double[] weights, double[] prevErrors, int[] active, double[] derivatives, int activeCount)
    {
        var count = errors.Length;

        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);
        ref var w = ref MemoryMarshal.GetArrayDataReference(weights);

        var k = 0;
        for (; k + 4 <= activeCount; k += 4)
        {
            int i0 = active[k], i1 = active[k + 1], i2 = active[k + 2], i3 = active[k + 3];
            double d0 = derivatives[k], d1 = derivatives[k + 1], d2 = derivatives[k + 2], d3 = derivatives[k + 3];
            double s0 = prevErrors[i0], s1 = prevErrors[i1], s2 = prevErrors[i2], s3 = prevErrors[i3];

            ref var w0 = ref Unsafe.Add(ref w, i0 * count);
            ref var w1 = ref Unsafe.Add(ref w, i1 * count);
            ref var w2 = ref Unsafe.Add(ref w, i2 * count);
            ref var w3 = ref Unsafe.Add(ref w, i3 * count);

            for (var j = 0; j < count; ++j)
            {
                var error = Unsafe.Add(ref e, j);
                s0 += error * Unsafe.Add(ref w0, j) * d0;
                s1 += error * Unsafe.Add(ref w1, j) * d1;
                s2 += error * Unsafe.Add(ref w2, j) * d2;
                s3 += error * Unsafe.Add(ref w3, j) * d3;
            }

            prevErrors[i0] = s0;
            prevErrors[i1] = s1;
            prevErrors[i2] = s2;
            prevErrors[i3] = s3;
        }

        for (; k < activeCount; ++k)
        {
            var i = active[k];
            var d = derivatives[k];
            var s = prevErrors[i];

            ref var row = ref Unsafe.Add(ref w, i * count);
            for (var j = 0; j < count; ++j)
            {
                s += Unsafe.Add(ref e, j) * Unsafe.Add(ref row, j) * d;
            }

            prevErrors[i] = s;
        }
    }

    // Writes the indexes of the values > 0 to indexes, returns their count.
    private static int FindPositive(double[] values, int[] indexes)
    {
        var count = 0;
        var i = 0;

        if (Vector.IsHardwareAccelerated)
        {
            ref var v = ref MemoryMarshal.GetArrayDataReference(values);
            var last = values.Length - Vector<double>.Count;

            for (; i <= last; i += Vector<double>.Count)
            {
                if (!Vector.GreaterThanAny(Vector.LoadUnsafe(ref v, (nuint)i), Vector<double>.Zero))
                {
                    continue;
                }

                for (var k = i; k < i + Vector<double>.Count; ++k)
                {
                    if (values[k] > 0)
                    {
                        indexes[count++] = k;
                    }
                }
            }
        }

        for (; i < values.Length; ++i)
        {
            if (values[i] > 0)
            {
                indexes[count++] = i;
            }
        }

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

    // destination[j] += value * source[j]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void MultiplyAdd(Span<double> destination, ReadOnlySpan<double> source, double value)
    {
        var j = 0;
        ref var dst = ref MemoryMarshal.GetReference(destination);
        ref var src = ref MemoryMarshal.GetReference(source);

        if (Vector.IsHardwareAccelerated && destination.Length >= Vector<double>.Count)
        {
            Vector<double> vValue = new(value);
            var last = destination.Length - Vector<double>.Count;

            for (; j <= last; j += Vector<double>.Count)
            {
                var d = Vector.LoadUnsafe(ref dst, (nuint)j);
                var s = Vector.LoadUnsafe(ref src, (nuint)j);
                (d + value * s).StoreUnsafe(ref dst, (nuint)j);
            }
        }

        for (; j < destination.Length; ++j)
        {
            Unsafe.Add(ref dst, j) += value * Unsafe.Add(ref src, j);
        }
    }

    // weights[j] += activation * errors[j] * learningRate
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UpdateWeights(Span<double> weights, double[] errors, double activation, double learningRate)
    {
        var j = 0;
        ref var w = ref MemoryMarshal.GetReference(weights);
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);

        if (Vector.IsHardwareAccelerated && weights.Length >= Vector<double>.Count)
        {
            Vector<double> vActivation = new(activation);
            Vector<double> vLearningRate = new(learningRate);
            var last = weights.Length - Vector<double>.Count;

            for (; j <= last; j += Vector<double>.Count)
            {
                var vw = Vector.LoadUnsafe(ref w, (nuint)j);
                var ve = Vector.LoadUnsafe(ref e, (nuint)j);
                (vw + vActivation * ve * vLearningRate).StoreUnsafe(ref w, (nuint)j);
            }
        }

        for (; j < weights.Length; ++j)
        {
            Unsafe.Add(ref w, j) += activation * Unsafe.Add(ref e, j) * learningRate;
        }
    }

    // g = activation * errors[j]; velocities[j] = MomentumBeta * velocities[j] + g; weights[j] += learningRate * velocities[j]
    private static void UpdateWeightsMomentum(Span<double> weights, Span<double> velocities, double[] errors, double activation, double learningRate)
    {
        var j = 0;
        ref var w = ref MemoryMarshal.GetReference(weights);
        ref var u = ref MemoryMarshal.GetReference(velocities);
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);

        if (Vector.IsHardwareAccelerated && weights.Length >= Vector<double>.Count)
        {
            Vector<double> vActivation = new(activation);
            Vector<double> vLearningRate = new(learningRate);
            Vector<double> vBeta = new(Optimizer.MomentumBeta);
            var last = weights.Length - Vector<double>.Count;

            for (; j <= last; j += Vector<double>.Count)
            {
                var vu = vBeta * Vector.LoadUnsafe(ref u, (nuint)j) + vActivation * Vector.LoadUnsafe(ref e, (nuint)j);
                vu.StoreUnsafe(ref u, (nuint)j);
                (Vector.LoadUnsafe(ref w, (nuint)j) + vLearningRate * vu).StoreUnsafe(ref w, (nuint)j);
            }
        }

        for (; j < weights.Length; ++j)
        {
            ref var vj = ref Unsafe.Add(ref u, j);
            vj = Optimizer.MomentumBeta * vj + activation * Unsafe.Add(ref e, j);
            Unsafe.Add(ref w, j) += learningRate * vj;
        }
    }

    // g = activation * errors[j]; m = b1 * m + (1 - b1) * g; v = b2 * v + (1 - b2) * g^2;
    // weights[j] += learningRate * (m * correction1) / (sqrt(v * correction2) + epsilon)
    private static void UpdateWeightsAdam(Span<double> weights, Span<double> m, Span<double> v, double[] errors, double activation,
        double learningRate, double correction1, double correction2)
    {
        const double b1 = Optimizer.AdamBeta1;
        const double b2 = Optimizer.AdamBeta2;

        var j = 0;
        ref var w = ref MemoryMarshal.GetReference(weights);
        ref var rm = ref MemoryMarshal.GetReference(m);
        ref var rv = ref MemoryMarshal.GetReference(v);
        ref var e = ref MemoryMarshal.GetArrayDataReference(errors);

        if (Vector.IsHardwareAccelerated && weights.Length >= Vector<double>.Count)
        {
            Vector<double> vActivation = new(activation);
            Vector<double> vStep = new(learningRate * correction1);
            Vector<double> vCorrection2 = new(correction2);
            Vector<double> vEpsilon = new(Optimizer.AdamEpsilon);
            Vector<double> vB1 = new(b1), vB1c = new(1 - b1), vB2 = new(b2), vB2c = new(1 - b2);
            var last = weights.Length - Vector<double>.Count;

            for (; j <= last; j += Vector<double>.Count)
            {
                var g = vActivation * Vector.LoadUnsafe(ref e, (nuint)j);
                var vm = vB1 * Vector.LoadUnsafe(ref rm, (nuint)j) + vB1c * g;
                var vv = vB2 * Vector.LoadUnsafe(ref rv, (nuint)j) + vB2c * g * g;
                vm.StoreUnsafe(ref rm, (nuint)j);
                vv.StoreUnsafe(ref rv, (nuint)j);
                (Vector.LoadUnsafe(ref w, (nuint)j) + vStep * vm / (Vector.SquareRoot(vv * vCorrection2) + vEpsilon)).StoreUnsafe(ref w, (nuint)j);
            }
        }

        var step = learningRate * correction1;
        for (; j < weights.Length; ++j)
        {
            var g = activation * Unsafe.Add(ref e, j);
            ref var mj = ref Unsafe.Add(ref rm, j);
            ref var vj = ref Unsafe.Add(ref rv, j);
            mj = b1 * mj + (1 - b1) * g;
            vj = b2 * vj + (1 - b2) * g * g;
            Unsafe.Add(ref w, j) += step * mj / (Math.Sqrt(vj * correction2) + Optimizer.AdamEpsilon);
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

        double total = 0;
        for (var j = 0; j < sums.Length; ++j)
        {
            total += activations[j] = Math.Exp(sums[j] - max);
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