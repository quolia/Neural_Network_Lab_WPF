using Qualia.Tools;

namespace Qualia.Models;

public sealed class LayerDataModel : ListXNode<LayerDataModel>
{
    public readonly int Id;
    public long VisualId;

    public readonly ListX<NeuronDataModel> Neurons;

    // Neurons state, indexed by neuron id.
    public readonly double[] X;
    public readonly double[] Activations;
    public readonly double[] Errors;

    // Weights from the neurons of this layer to the neurons of the next layer.
    // Row-major: the weight from neuron i to next layer neuron j is Weights[i * WeightsPerNeuron + j].
    public readonly double[] Weights;
    public readonly int WeightsPerNeuron;

    // The optimizer state of every weight, laid out as Weights, created on the first use:
    // Momentum keeps the velocities in Moments1, Adam keeps the first and the second moments.
    public double[] Moments1;
    public double[] Moments2;

    // Scratch buffers for FeedForward and BackPropagation:
    // the indexes of the active neurons and their activation function derivatives.
    public readonly int[] ActiveNeurons;
    public readonly double[] Derivatives;

    public bool IsOutputLayer => Next == null;
    public bool IsInputLayer => Previous == null;

    public LayerDataModel(int id, int neuronsCount, int weightsCountPerNeuron)
    {
        Id = id;

        X = new double[neuronsCount];
        Activations = new double[neuronsCount];
        Errors = new double[neuronsCount];
        ActiveNeurons = new int[neuronsCount];
        Derivatives = new double[neuronsCount];

        WeightsPerNeuron = weightsCountPerNeuron;
        Weights = new double[neuronsCount * weightsCountPerNeuron];

        var neurons = new NeuronDataModel[neuronsCount];
        for (var i = 0; i < neuronsCount; ++i)
        {
            neurons[i] = new(i, this);
        }

        Neurons = new(neurons);
    }
}
