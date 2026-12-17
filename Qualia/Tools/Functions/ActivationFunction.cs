using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Qualia.Tools.Functions;

public unsafe class ActivationFunction : BaseFunction<ActivationFunction>
{
    public readonly delegate*<double, double, double> Do; // x, a, f
    public readonly delegate*<double, double, double, double> Derivative; // x, f, a, f'

    // The same functions for a whole layer at once, or null. The activation function parameter is not used in them.
    public readonly delegate*<float[], float[], void> DoLayer; // x[], f[]
    public readonly delegate*<float[], float[], void> LayerDerivative; // f[], f'[]

    public ActivationFunction(delegate*<double, double, double> doFunc,
        delegate*<double, double, double, double> derivativeFunc,
        delegate*<float[], float[], void> doLayerFunc = null,
        delegate*<float[], float[], void> layerDerivativeFunc = null)
        : base(nameof(LogisticSigmoid))
    {
        Do = doFunc;
        Derivative = derivativeFunc;
        DoLayer = doLayerFunc;
        LayerDerivative = layerDerivativeFunc;
    }

    private interface IVectorFunction
    {
        static abstract Vector<float> Do(Vector<float> value);
    }

    // results[i] = f(values[i]). The results can be the same array as the values.
    private static void ForEach<TFunction>(float[] values, float[] results) where TFunction : IVectorFunction
    {
        var size = Vector<float>.Count;
        var count = values.Length;

        if (count < size)
        {
            Span<float> buffer = stackalloc float[size];
            buffer.Clear();
            values.CopyTo(buffer);
            TFunction.Do(new Vector<float>(buffer)).CopyTo(buffer);
            buffer[..count].CopyTo(results);
            return;
        }

        ref var v = ref MemoryMarshal.GetArrayDataReference(values);
        ref var r = ref MemoryMarshal.GetArrayDataReference(results);

        // The last vector can overlap the previous one, so it is calculated before its values are replaced.
        var last = count - size;
        var lastResult = TFunction.Do(Vector.LoadUnsafe(ref v, (nuint)last));

        for (var i = 0; i < last; i += size)
        {
            TFunction.Do(Vector.LoadUnsafe(ref v, (nuint)i)).StoreUnsafe(ref r, (nuint)i);
        }

        lastResult.StoreUnsafe(ref r, (nuint)last);
    }

    /// <summary>
    /// results[i] = exp(values[i])
    /// </summary>
    public static void Exp(float[] values, float[] results) => ForEach<ExpFunction>(values, results);

    // The result near zero is a difference of two almost equal numbers, so it is calculated with double: float would lose the most of its digits.
    private static Vector<float> CalculateTanh(Vector<float> x, double scale)
    {
        Vector.Widen(x, out var low, out var high);
        return Vector.Narrow(Do(low, scale), Do(high, scale));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector<double> Do(Vector<double> x, double scale)
        {
            // tanh(scale * x). The function is odd. This form does not overflow for a big x.
            var exp = Vector.Exp(new Vector<double>(-2 * scale) * Vector.Abs(x));
            return Vector.CopySign((Vector<double>.One - exp) / (Vector<double>.One + exp), x);
        }
    }

    private readonly struct ExpFunction : IVectorFunction
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<float> Do(Vector<float> value) => Vector.Exp(value);
    }

    public sealed unsafe class LogisticSigmoid // Logistic, sigmoid, or soft step.
    {
        public static readonly string Description = "f(x) = 1 / (1 + exp(-x))";
        public static readonly string DerivativeDescription = "f(x)' = f(x) * (1 - f(x))";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative, &DoLayer, &LayerDerivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => 1 / (1 + MathX.Exp(-x));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => f * (1 - f);

        private static void DoLayer(float[] x, float[] f) => ForEach<VectorDo>(x, f);

        private static void LayerDerivative(float[] f, float[] derivatives) => ForEach<VectorDerivative>(f, derivatives);

        private readonly struct VectorDo : IVectorFunction
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static Vector<float> Do(Vector<float> x) => Vector<float>.One / (Vector<float>.One + Vector.Exp(-x));
        }

        private readonly struct VectorDerivative : IVectorFunction
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static Vector<float> Do(Vector<float> f) => f * (Vector<float>.One - f);
        }
    }

    public sealed unsafe class SymmetricSigmoid
    {
        public static readonly string Description = "f(x) = 2 * sigmoid(x) - 1";
        public static readonly string DerivativeDescription = "f(z=sigmoid(x))' = 2 * z * (1 - z)";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative, &DoLayer, &LayerDerivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => 2 * LogisticSigmoid.Do(x, 1) - 1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a)
        {
            var sigmoid = LogisticSigmoid.Do(x, 1);
            return 2 * sigmoid * (1 - sigmoid);
        }

        private static void DoLayer(float[] x, float[] f) => ForEach<VectorDo>(x, f);

        private static void LayerDerivative(float[] f, float[] derivatives) => ForEach<VectorDerivative>(f, derivatives);

        private readonly struct VectorDo : IVectorFunction
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static Vector<float> Do(Vector<float> x) => CalculateTanh(x, 0.5); // 2 * sigmoid(x) - 1 = tanh(x / 2)
        }

        private readonly struct VectorDerivative : IVectorFunction
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static Vector<float> Do(Vector<float> f)
            {
                // f = 2 * sigmoid - 1, so 2 * sigmoid * (1 - sigmoid) = (1 - f * f) / 2
                return (Vector<float>.One - f * f) * new Vector<float>(0.5f);
            }
        }
    }

    public sealed unsafe class Identiy
    {
        public static readonly string Description = "f(x) = x";
        public static readonly string DerivativeDescription = "f(x)' = 1";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Do(double x, double a) => x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Derivative(double x, double f, double a) => 1;
    }

    public sealed unsafe class Linear
    {
        public static readonly string Description = "f(x, a) = ax, (a -> multiplier)";
        public static readonly string DerivativeDescription = "f(x, a)' = a, (a -> multiplier)";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Do(double x, double a) => a * x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double Derivative(double x, double f, double a) => a;
    }

    public sealed unsafe class Softsign
    {
        public static readonly string Description = "f(x) = x / (1 + |x|)";
        public static readonly string DerivativeDescription = "f(x)' = 1 / (1 + |x|)^2";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x / (1 + MathX.Abs(x));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => 1 / Math.Pow(1 + MathX.Abs(f), 2);
    }

    public sealed unsafe class Tanh // Hyperbolic tangent.
    {
        public static readonly string Description = "f(x) = (exp(x) - exp(-x)) / (exp(x) + exp(-x))";
        public static readonly string DerivativeDescription = "f(x)' = 1 - f(x)^2";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative, &DoLayer, &LayerDerivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => (Math.Exp(x) - Math.Exp(-x)) / (Math.Exp(x) + Math.Exp(-x));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => 1 - f * f;

        private static void DoLayer(float[] x, float[] f) => ForEach<VectorDo>(x, f);

        private static void LayerDerivative(float[] f, float[] derivatives) => ForEach<VectorDerivative>(f, derivatives);

        private readonly struct VectorDo : IVectorFunction
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static Vector<float> Do(Vector<float> x) => CalculateTanh(x, 1);
        }

        private readonly struct VectorDerivative : IVectorFunction
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static Vector<float> Do(Vector<float> f) => Vector<float>.One - f * f;
        }
    }

    public sealed unsafe class ReLu // Rectified linear unit.
    {
        public static readonly string Description = "f(x) = ... 0 if x <= 0 ... x if x > 0";
        public static readonly string DerivativeDescription = "f(x)' = ... 0 if x < 0 ... 1 if x > 0 ... undefined(0) if x = 0";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x <= 0 ? 0 : x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => x <= 0 ? 0 : 1;
    }

    public sealed unsafe class LeakyReLu // Leaky rectified linear unit.
    {
        public static readonly string Description = "f(x) = ... 0.01 * x if x < 0 ... x if x >= 0";
        public static readonly string DerivativeDescription = "f(x)' = ... 0.01 if x < 0 ... 1 if x >= 0";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x < 0 ? 0.01 * x : x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => x < 0 ? 0.01 : 1;
    }

    //Gaussian Error Linear Unit (GELU)[5]

    public sealed unsafe class StepConst
    {
        public static readonly string Description = "f(x, a) = if (x > 0) => (a) else => (-a), (a -> multiplier)";
        public static readonly string DerivativeDescription = "f(x, a)' = 0, (a -> not used)";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x > 0 ? a : -a;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => 0;
    }

    public sealed unsafe class BinaryStep
    {
        public static readonly string Description = "f(x) = 0 if x < 0 ... 1 if x >= 0";
        public static readonly string DerivativeDescription = "f(x)' = 0 if x <> 0 ... undefined(0) if x = 0";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x <= 0 ? 0 : 1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => 0;
    }

    public sealed unsafe class Softplus
    {
        public static readonly string Description = "f(x) = ln(1 + exp(x))";
        public static readonly string DerivativeDescription = "f(x)' = 1 / (1 + exp(-x))";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => Math.Log(1 + Math.Exp(x));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => 1 / (1 + Math.Exp(-x));
    }

    public sealed unsafe class ELU // Exponential linear unit.
    {
        public static readonly string Description = "f(x) = ... (exp(x) - 1) if x <= 0 ... x if x > 0";
        public static readonly string DerivativeDescription = "f(x)' = ... exp(x) if x < 0 ... 1 if x >= 0";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x > 0 ? x : Math.Exp(x) - 1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => x < 0 ? Math.Exp(x) : 1;
    }

    public sealed unsafe class SELU // Scaled exponential linear unit.
    {
        public static readonly string Description = "f(x) = ... 1.0507 * 1.67326 * (exp(x) - 1) if x < 0 ... x if x >= 0";
        public static readonly string DerivativeDescription = "f(x)' = ... 1.0507 * 1.67326 * exp(x) if x < 0 ... 1.0507 if x >= 0";

        public static readonly ActivationFunction Instance = new(&Do, &Derivative);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Do(double x, double a) => x < 0 ? 1.0507 * 1.67326 * (Math.Exp(x) - 1) : x;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static double Derivative(double x, double f, double a) => x < 0 ? 1.0507 * 1.67326 * Math.Exp(x) : 1.0507;
    }
}