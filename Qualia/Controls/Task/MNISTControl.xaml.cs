using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using Qualia.Controls.Base;
using Qualia.Tools;
using Qualia.Tools.Managers;

namespace Qualia.Controls.Task;

public sealed partial class MNISTControl : BaseUserControl
{
    // All the images are kept in a few arrays, because the task takes a random image in every round,
    // and separate objects would be read from the memory several times slower.

    // The number on every image.
    private byte[] _labels = Array.Empty<byte>();

    // Most of the pixels of an image are empty, so only the others are kept: the index of a pixel * 256 + its brightness.
    // The pixels of the image i are _pixels[_pixelsStart[i].._pixelsStart[i + 1]].
    private int[] _pixels = Array.Empty<int>();
    private int[] _pixelsStart = new int[1];

    public ReadOnlySpan<byte> Labels => _labels;
    public ReadOnlySpan<int> GetPixels(int image) => _pixels.AsSpan(_pixelsStart[image].._pixelsStart[image + 1]);

    private readonly string _imagesGzPath = Path.Combine(FileHelper.MnistPath, "train-images-idx3-ubyte.gz");
    private readonly string _labelsGzPath = Path.Combine(FileHelper.MnistPath, "train-labels-idx1-ubyte.gz");

    private readonly string _imagesPath = Path.Combine(FileHelper.MnistPath, "images.bin");
    private readonly string _labelsPath = Path.Combine(FileHelper.MnistPath, "labels.bin");

    public MNISTControl()
        : base(0)
    {
        InitializeComponent();
    }

    public int MaxNumber => (int)CtlMaxNumber.Value;
    public int MinNumber => (int)CtlMinNumber.Value;

    private void Parameter_OnChanged(ApplyAction action)
    {
        if (action.Param == Notification.ParameterChanged.Invalidate)
        {
            InvalidateValue();
            OnChanged(action);
            return;
        }

        var isValid = IsValid();
        if (!isValid)
        {
            action.Param = Notification.ParameterChanged.Invalidate;
        }

        OnChanged(action);
    }

    // IConfigParam

    public override void SetConfig(Config config)
    {
        Qualia.Tools.Range.ForEach(this.FindVisualChildren<IConfigParam>(), param => param.SetConfig(config));
    }

    public override void LoadConfig()
    {
        Qualia.Tools.Range.ForEach(this.FindVisualChildren<IConfigParam>(), param => param.LoadConfig());

        if (!File.Exists(_imagesPath))
        {
            try
            {
                if (!File.Exists(_imagesGzPath))
                {
                    throw new Exception($"Cannot find file \"{_imagesGzPath}\".");
                }

                Decompress(_imagesGzPath, _imagesPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Cannot open MNIST images file.\r\n\r\n" + ex.Message);
                return;
            }
        }

        LoadImages(_imagesPath);

        //


        if (!File.Exists(_labelsPath))
        {
            try
            {
                if (!File.Exists(_labelsGzPath))
                {
                    throw new Exception($"Cannot find file \"{_labelsGzPath}\".");
                }

                Decompress(_labelsGzPath, _labelsPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Cannot open MNIST labels file.\r\n\r\n" + ex.Message);
                return;
            }
        }

        LoadLabels(_labelsPath);
    }

    public override void SaveConfig()
    {
        Qualia.Tools.Range.ForEach(this.FindVisualChildren<IConfigParam>(), param => param.SaveConfig());
    }

    public override void RemoveFromConfig()
    {
        Qualia.Tools.Range.ForEach(this.FindVisualChildren<IConfigParam>(), param => param.RemoveFromConfig());
    }

    public override bool IsValid()
    {
        return this.FindVisualChildren<IConfigParam>().All(param => param.IsValid());
    }

    public override void SetOnChangeEvent(ActionManager.ApplyActionDelegate onChange)
    {
        this.SetUIHandler(onChange);
        Qualia.Tools.Range.ForEach(this.FindVisualChildren<IConfigParam>(), param => param.SetOnChangeEvent(Parameter_OnChanged));
    }

    public override void InvalidateValue()
    {
        this.GetConfigParams().ForEach(p => p.InvalidateValue());
    }

    //

    private void LoadImages(string fileName)
    {
        ClearImages();

        if (!File.Exists(fileName))
        {
            return;
        }

        var buffer = new byte[4];

        using var file = File.OpenRead(fileName);

        if (file.Read(buffer, 0, buffer.Length) != buffer.Length)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        if (BitConverter.IsLittleEndian)
        {
            buffer = Enumerable.Reverse(buffer).ToArray();
        }

        var magicNumber = BitConverter.ToInt32(buffer, 0);
        if (magicNumber != 2051)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        if (file.Read(buffer, 0, buffer.Length) != buffer.Length)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        if (BitConverter.IsLittleEndian)
        {
            buffer = Enumerable.Reverse(buffer).ToArray();
        }

        var numberOfImages = BitConverter.ToInt32(buffer, 0);

        if (file.Read(buffer, 0, buffer.Length) != buffer.Length)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        if (BitConverter.IsLittleEndian)
        {
            buffer = Enumerable.Reverse(buffer).ToArray();
        }

        var numberOfRows = BitConverter.ToInt32(buffer, 0);
        if (numberOfRows != 28)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        if (file.Read(buffer, 0, buffer.Length) != buffer.Length)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        if (BitConverter.IsLittleEndian)
        {
            buffer = Enumerable.Reverse(buffer).ToArray();
        }

        var numberOfColumns = BitConverter.ToInt32(buffer, 0);
        if (numberOfColumns != 28)
        {
            throw new Exception("Invalid MNIST images file format.");
        }

        List<int> pixels = new(numberOfImages * 160); // There are about 150 not empty pixels in an image.
        var pixelsStart = new int[numberOfImages + 1];

        var image = new byte[28 * 28];
        for (var i = 0; i < numberOfImages; ++i)
        {
            if (file.Read(image, 0, image.Length) != image.Length)
            {
                throw new Exception("Invalid MNIST images file format.");
            }

            for (var k = 0; k < image.Length; ++k)
            {
                if (image[k] != 0)
                {
                    pixels.Add(k << 8 | image[k]);
                }
            }

            pixelsStart[i + 1] = pixels.Count;
        }

        _labels = new byte[numberOfImages];
        _pixels = pixels.ToArray();
        _pixelsStart = pixelsStart;
    }

    private void ClearImages()
    {
        _labels = Array.Empty<byte>();
        _pixels = Array.Empty<int>();
        _pixelsStart = new int[1];
    }

    private void LoadLabels(string fileName)
    {
        if (!File.Exists(fileName))
        {
            return;
        }

        var buffer = new byte[4];

        using var file = File.OpenRead(fileName);

        if (file.Read(buffer, 0, buffer.Length) != buffer.Length)
        {
            throw new Exception("Invalid MNIST labels file format.");
        }

        if (BitConverter.IsLittleEndian)
        {
            buffer = Enumerable.Reverse(buffer).ToArray();
        }

        var magicNumber = BitConverter.ToInt32(buffer, 0);
        if (magicNumber != 2049)
        {
            throw new Exception("Invalid MNIST labels file format.");
        }

        if (file.Read(buffer, 0, buffer.Length) != buffer.Length)
        {
            throw new Exception("Invalid MNIST labels file format.");
        }

        if (BitConverter.IsLittleEndian)
        {
            buffer = Enumerable.Reverse(buffer).ToArray();
        }

        var numberOfImages = BitConverter.ToInt32(buffer, 0);
        if (numberOfImages != _labels.Length)
        {
            throw new Exception("Invalid MNIST labels file format.");
        }

        for (var i = 0; i < numberOfImages; ++i)
        {
            _labels[i] = (byte)file.ReadByte();
        }
    }

    private void Decompress(string sourceGz, string destBin)
    {
        using var srcStream = File.OpenRead(sourceGz);
        using var targetStream = File.OpenWrite(destBin);
        using GZipStream decompressionStream = new(srcStream, CompressionMode.Decompress, false);
        decompressionStream.CopyTo(targetStream);
    }
}
