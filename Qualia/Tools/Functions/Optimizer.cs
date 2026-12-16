namespace Qualia.Tools.Functions;

public enum OptimizerKind
{
    Sgd,
    Momentum,
    Adam
}

/// <summary>
/// The rule that changes the weights in back propagation, by the gradient g = activation * error.
/// Only the weights from the neurons with a non-zero activation are changed in a round,
/// so Momentum and Adam keep and change their state of the other weights only when these weights take part again.
/// </summary>
public sealed class Optimizer : BaseFunction<Optimizer>
{
    public const double MomentumBeta = 0.9;
    public const double AdamBeta1 = 0.9;
    public const double AdamBeta2 = 0.999;
    public const double AdamEpsilon = 1e-8;

    public readonly OptimizerKind Kind;

    private Optimizer(OptimizerKind kind)
        : base(defaultFunction: nameof(SGD))
    {
        Kind = kind;
    }

    public sealed class SGD
    {
        public static readonly string Description = "weight += learning rate * g";

        public static readonly Optimizer Instance = new(OptimizerKind.Sgd);
    }

    public sealed class Momentum
    {
        public static readonly string Description = "v = 0.9 * v + g ... weight += learning rate * v";

        public static readonly Optimizer Instance = new(OptimizerKind.Momentum);
    }

    public sealed class Adam
    {
        public static readonly string Description = "m = 0.9 * m + 0.1 * g, v = 0.999 * v + 0.001 * g^2 ... weight += learning rate * m' / (sqrt(v') + 1e-8), m' and v' with the bias correction. Learning rate is about 0.001 - 0.01.";

        public static readonly Optimizer Instance = new(OptimizerKind.Adam);
    }
}
