using System.Numerics;
using Qualia.Tools;

namespace Qualia.Models;

public sealed class LayerDataModel : ListXNode<LayerDataModel>
{
    public readonly int Id;
    public long VisualId;

    public readonly ListX<NeuronDataModel> Neurons;

    // The calculations use float: it is enough for the training, and a vector holds twice more values than with double.

    // Neurons state, indexed by neuron id.
    public readonly float[] X;
    public readonly float[] Activations;
    public readonly float[] Errors;

    // Weights from the neurons of this layer to the neurons of the next layer.
    // Row-major: the weight from neuron i to next layer neuron j is Weights[i * WeightsStride + j].
    // A row is padded to a whole number of vectors, so the loops over it have no scalar tail.
    // The padding is not a part of the network, its values are never used.
    public readonly float[] Weights;
    public readonly int WeightsPerNeuron;
    public readonly int WeightsStride;

    // The optimizer state of every weight, laid out as Weights, created on the first use:
    // Momentum keeps the velocities in Moments1, Adam keeps the first and the second moments.
    public float[] Moments1;
    public float[] Moments2;

    // Scratch buffers for FeedForward and BackPropagation:
    // the indexes of the active neurons, and the activation function derivatives of the neurons.
    public readonly int[] ActiveNeurons;
    public readonly float[] Derivatives;

    // The state of ActiveNeurons after FeedForward: their count, and if they are all the neurons with a non-zero activation.
    public int ActiveNeuronsCount;
    public bool IsActiveNeuronsAllNonZero;

    // True if the task has already filled ActiveNeurons together with the input, so FeedForward does not have to look for them.
    // It is valid for one FeedForward only.
    public bool IsActiveNeuronsReady;

    // The sums and the errors of the next layer, padded as a row of Weights.
    public readonly float[] NextSums;
    public readonly float[] NextErrors;

    public bool IsOutputLayer => Next == null;
    public bool IsInputLayer => Previous == null;

    public LayerDataModel(int id, int neuronsCount, int weightsCountPerNeuron)
    {
        Id = id;

        X = new float[neuronsCount];
        Activations = new float[neuronsCount];
        Errors = new float[neuronsCount];
        ActiveNeurons = new int[neuronsCount];
        Derivatives = new float[neuronsCount];

        WeightsPerNeuron = weightsCountPerNeuron;
        WeightsStride = (weightsCountPerNeuron + Vector<float>.Count - 1) / Vector<float>.Count * Vector<float>.Count;
        Weights = new float[neuronsCount * WeightsStride];
        NextSums = new float[WeightsStride];
        NextErrors = new float[WeightsStride];

        var neurons = new NeuronDataModel[neuronsCount];
        for (var i = 0; i < neuronsCount; ++i)
        {
            neurons[i] = new(i, this);
        }

        Neurons = new(neurons);
    }
}
