using System.Runtime.CompilerServices;
using Qualia.Tools;
using Qualia.Tools.Functions;

namespace Qualia.Models;

public sealed class NeuronDataModel : ListXNode<NeuronDataModel>
{
    public readonly int Id;
    public long VisualId;

    // The neuron state is stored in the arrays of its layer (see LayerDataModel),
    // so that FeedForward and BackPropagation can work with contiguous memory.
    // It is stored as float, so a value that is set can be rounded.
    private readonly float[] _x;
    private readonly float[] _activations;
    private readonly float[] _errors;

    public ActivationFunction ActivationFunction;
    public double ActivationFunctionParam;

    public readonly ListX<WeightDataModel> Weights;

    public double Target;

    public string Label; // Neuron text description.

    public double PositiveTargetValue; // Neuron positive target.
    public double NegativeTargetValue; // Neuron negative target.

    public NeuronDataModel(int id, LayerDataModel layer)
    {
        Id = id;

        _x = layer.X;
        _activations = layer.Activations;
        _errors = layer.Errors;

        var weightsCount = layer.WeightsPerNeuron;
        var weightsOffset = id * layer.WeightsStride;

        var weights = new WeightDataModel[weightsCount];
        for (var i = 0; i < weightsCount; ++i)
        {
            weights[i] = new(i, layer.Weights, weightsOffset + i);
        }

        Weights = new(weights);
    }

    // Value used as a parameter of activation function.
    public double X
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _x[Id];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => _x[Id] = (float)value;
    }

    public double Activation
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _activations[Id];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => _activations[Id] = (float)value;
    }

    public double Error
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _errors[Id];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => _errors[Id] = (float)value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double AxW(NeuronDataModel neuron) => Activation * WeightTo(neuron).Weight;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public WeightDataModel WeightTo(NeuronDataModel neuron) => Weights[neuron.Id];
}

// The weight value is stored in the weights matrix of its layer (see LayerDataModel).
public sealed class WeightDataModel(int id, float[] weights, int index) : ListXNode<WeightDataModel>
{
    public readonly int Id = id;

    public double Weight
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => weights[index];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => weights[index] = (float)value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(double weight) => Weight += weight;
}
