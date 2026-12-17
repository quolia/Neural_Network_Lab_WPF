using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Qualia.Controls.Splash;

// The animated network of the splash and version windows: signals run from the input layer to the output one and light up the neurons.
// The colors are the same as in the network presenter: red for the positive weights, blue for the negative ones.
public sealed class SplashNetwork : FrameworkElement
{
    private const double BUILD_TIME = 0.8; // All times are in seconds.
    private const double WAVE_START = 0.5;
    private const double WAVE_PERIOD = 1.7;
    private const double LAYER_TIME = 0.42;

    private const double GLOW_RADIUS = 24;
    private const double STATIC_TIME = WAVE_START + 3 * LAYER_TIME;

    private static readonly int[] s_layers = { 5, 8, 9, 7, 3 };

    private static readonly Color s_positive = Color.FromRgb(0xF0, 0x3E, 0x5E);
    private static readonly Color s_negative = Color.FromRgb(0x2F, 0x78, 0xF0);

    private readonly record struct Neuron(double X, double Y, double Power, int Sign);
    private readonly record struct Link(int Layer, int From, int To, double Power, int Sign, double Delay);

    private readonly Neuron[][] _neurons;
    private readonly Link[] _links;

    private readonly Palette[] _palettes = { new(s_negative), new(s_positive) };
    private readonly Stopwatch _time = new();

    public SplashNetwork()
    {
        // The picture is always the same.
        Random random = new(7);

        _neurons = new Neuron[s_layers.Length][];
        for (var layer = 0; layer < s_layers.Length; ++layer)
        {
            var count = s_layers[layer];
            _neurons[layer] = new Neuron[count];

            for (var i = 0; i < count; ++i)
            {
                // From 0 to 1, a small layer takes a part of the height.
                var x = (double)layer / (s_layers.Length - 1);
                var y = 0.5 + (i - (count - 1) / 2.0) / 8;

                _neurons[layer][i] = new(x, y, 0.25 + 0.75 * random.NextDouble(), random.Next(2));
            }
        }

        // The last layer gives one clear answer.
        for (var i = 0; i < _neurons[^1].Length; ++i)
        {
            _neurons[^1][i] = _neurons[^1][i] with { Power = i == 1 ? 1.4 : 0.1, Sign = 1 };
        }

        List<Link> links = new();
        for (var layer = 0; layer < s_layers.Length - 1; ++layer)
        {
            for (var i = 0; i < s_layers[layer]; ++i)
            {
                for (var j = 0; j < s_layers[layer + 1]; ++j)
                {
                    var power = random.NextDouble();
                    links.Add(new(layer, i, j, power * power, random.Next(2), 0.25 * random.NextDouble()));
                }
            }
        }
        _links = links.ToArray();

        // The event is static: without the unsubscription it would draw the network of a closed window forever.
        IsVisibleChanged += (_, _) =>
        {
            CompositionTarget.Rendering -= OnRendering;

            if (IsVisible && SystemParameters.ClientAreaAnimation)
            {
                _time.Restart();
                CompositionTarget.Rendering += OnRendering;
            }
        };
    }

    private void OnRendering(object sender, EventArgs e) => InvalidateVisual();

    protected override void OnRender(DrawingContext context)
    {
        var time = SystemParameters.ClientAreaAnimation ? _time.Elapsed.TotalSeconds : STATIC_TIME;

        foreach (var link in _links)
        {
            DrawLink(context, link, time);
        }

        for (var layer = 0; layer < _neurons.Length; ++layer)
        {
            foreach (var neuron in _neurons[layer])
            {
                DrawNeuron(context, neuron, layer, time);
            }
        }
    }

    private void DrawLink(DrawingContext context, Link link, double time)
    {
        var from = GetPoint(_neurons[link.Layer][link.From]);
        var to = GetPoint(_neurons[link.Layer + 1][link.To]);
        var palette = _palettes[link.Sign];

        // The link grows from its first neuron.
        var length = Smooth((time - link.Layer * BUILD_TIME / s_layers.Length) / 0.45);
        if (length <= 0)
        {
            return;
        }

        context.DrawLine(palette.GetThinPen(0.1 + 0.35 * link.Power), from, from + (to - from) * length);

        // A signal is drawn only for the strong weights.
        var wave = GetWaveTime(time, link.Layer);
        var position = (wave / LAYER_TIME - link.Delay) / (1 - link.Delay);
        if (link.Power < 0.35 || wave < 0 || position < 0 || position > 1)
        {
            return;
        }

        var head = from + (to - from) * position;
        var tail = from + (to - from) * Math.Max(0, position - 0.22);
        context.DrawLine(palette.GetThickPen(0.35 + 0.6 * link.Power), tail, head);
        context.DrawEllipse(palette.GetDarkBrush(1), null, head, 2, 2);
    }

    private void DrawNeuron(DrawingContext context, Neuron neuron, int layer, double time)
    {
        var size = Smooth((time - layer * BUILD_TIME / s_layers.Length) / 0.3);
        if (size <= 0)
        {
            return;
        }

        var point = GetPoint(neuron);
        var palette = _palettes[neuron.Sign];

        // A neuron lights up when the signals come to it, and then goes out slowly.
        var light = 0.0;
        var wave = GetWaveTime(time, layer);
        if (wave >= 0)
        {
            light = neuron.Power * Math.Min(1, wave / 0.08) * Math.Exp(-wave * 1.7);
        }

        var radius = size * (4.2 + 1.8 * light);
        var glow = GLOW_RADIUS * (0.6 + 0.6 * light);

        context.DrawEllipse(palette.GetGlowBrush(0.12 + 0.75 * light), null, point, size * glow, size * glow);
        context.DrawEllipse(palette.GetBrush(1), null, point, radius, radius);
        context.DrawEllipse(palette.GetDarkBrush(light), null, point, radius, radius);
        context.DrawEllipse(palette.GetLightBrush(light), null, point, radius * 0.45, radius * 0.45);
    }

    // The time passed since the last wave came to the layer, less than zero if there was no wave yet.
    private static double GetWaveTime(double time, int layer)
    {
        var wave = time - WAVE_START - layer * LAYER_TIME;
        return wave < 0 ? -1 : wave % WAVE_PERIOD;
    }

    private Point GetPoint(Neuron neuron) => new(neuron.X * ActualWidth, neuron.Y * ActualHeight);

    private static double Smooth(double value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    // The brushes and pens of one color with different opacity. They are created once and frozen,
    // so a frame does not create anything.
    private sealed class Palette
    {
        private const int LEVELS = 32;

        private readonly Brush[] _brushes = new Brush[LEVELS + 1];
        private readonly Brush[] _darkBrushes = new Brush[LEVELS + 1];
        private readonly Brush[] _lightBrushes = new Brush[LEVELS + 1];
        private readonly Brush[] _glowBrushes = new Brush[LEVELS + 1];
        private readonly Pen[] _thinPens = new Pen[LEVELS + 1];
        private readonly Pen[] _thickPens = new Pen[LEVELS + 1];

        public Palette(Color color)
        {
            var dark = color * 0.75f + Colors.Black * 0.25f;
            var light = color * 0.1f + Colors.White * 0.9f;

            for (var i = 0; i <= LEVELS; ++i)
            {
                var alpha = (byte)(255 * i / LEVELS);

                _brushes[i] = new SolidColorBrush(WithAlpha(color, alpha));
                _darkBrushes[i] = new SolidColorBrush(WithAlpha(dark, alpha));
                _lightBrushes[i] = new SolidColorBrush(WithAlpha(light, alpha));
                _glowBrushes[i] = new RadialGradientBrush(new GradientStopCollection
                {
                    new(WithAlpha(color, alpha), 0),
                    new(WithAlpha(color, (byte)(alpha / 4)), 0.5),
                    new(WithAlpha(color, 0), 1)
                });
                _thinPens[i] = new(_brushes[i], 1);
                _thickPens[i] = new(_brushes[i], 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

                _brushes[i].Freeze();
                _darkBrushes[i].Freeze();
                _lightBrushes[i].Freeze();
                _glowBrushes[i].Freeze();
                _thinPens[i].Freeze();
                _thickPens[i].Freeze();
            }
        }

        public Brush GetBrush(double opacity) => _brushes[GetLevel(opacity)];
        public Brush GetDarkBrush(double opacity) => _darkBrushes[GetLevel(opacity)];
        public Brush GetLightBrush(double opacity) => _lightBrushes[GetLevel(opacity)];
        public Brush GetGlowBrush(double opacity) => _glowBrushes[GetLevel(opacity)];
        public Pen GetThinPen(double opacity) => _thinPens[GetLevel(opacity)];
        public Pen GetThickPen(double opacity) => _thickPens[GetLevel(opacity)];

        private static int GetLevel(double opacity) => (int)Math.Round(Math.Clamp(opacity, 0, 1) * LEVELS);

        private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
    }
}
