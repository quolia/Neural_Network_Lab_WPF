using System;
using System.Runtime.CompilerServices;
using Qualia.Models;

namespace Qualia.Tools.Functions;

public unsafe class CostFunction : BaseFunction<CostFunction>
{
    public readonly delegate*<NetworkDataModel, double> Do;
    public readonly delegate*<NetworkDataModel, NeuronDataModel, double> Derivative;

    /// <summary>
    /// The output layer activations are softmax of the sums, instead of the output neurons activation functions,
    /// and Derivative is the error of the output neuron by the sum (the activation function derivative is not used).
    /// </summary>
    public readonly bool IsSoftmaxOutput;

    public CostFunction(delegate*<NetworkDataModel, double> doFunc, delegate*<NetworkDataModel, NeuronDataModel, double> doDerivative, bool isSoftmaxOutput = false)
        : base(defaultFunction: nameof(MeanSquaredError))
    {
        Do = doFunc;
        Derivative = doDerivative;
        IsSoftmaxOutput = isSoftmaxOutput;
    }

    public sealed unsafe class MeanSquaredError
    {
        public static readonly string Description = "f(network) = network.layers.last.neurons.sum((neuron.target - neuron.activation) ^ 2)";
        public static readonly string DerivativeDescription = "f(network)' = network.layers.last.neurons(neuron.target - neuron.activation)";

        public static readonly CostFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(NetworkDataModel networkModel)
        {
            double sum = 0;
            var neuronModel = networkModel.Layers.Last.Neurons.First;

            while (neuronModel != null)
            {
                var diff = neuronModel.Target - neuronModel.Activation;
                sum += diff * diff;

                neuronModel = neuronModel.Next;
            }

            return sum;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(NetworkDataModel networkModel, NeuronDataModel neuronModel)
        {
            return neuronModel.Target - neuronModel.Activation;
        }
    }

    public sealed unsafe class CrossEntropy
    {
        public static readonly string Description = "Softmax on the output layer: neuron.activation = exp(neuron.x) / sum(exp(x)), the output neurons activation functions are not used. ... f(network) = -network.layers.last.neurons.sum(neuron.target * ln(neuron.activation))";
        public static readonly string DerivativeDescription = "f(network)' by neuron.x = neuron.target - neuron.activation";

        public static readonly CostFunction Instance = new(&Do, &Derivative, isSoftmaxOutput: true);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(NetworkDataModel networkModel)
        {
            double sum = 0;
            var neuronModel = networkModel.Layers.Last.Neurons.First;

            while (neuronModel != null)
            {
                if (neuronModel.Target != 0)
                {
                    sum -= neuronModel.Target * Math.Log(Math.Max(neuronModel.Activation, double.Epsilon));
                }

                neuronModel = neuronModel.Next;
            }

            return sum;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(NetworkDataModel networkModel, NeuronDataModel neuronModel)
        {
            return neuronModel.Target - neuronModel.Activation;
        }
    }
}