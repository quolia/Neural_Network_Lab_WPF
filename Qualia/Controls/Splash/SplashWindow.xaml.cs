using Qualia.Tools;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Qualia.Controls.Splash;

// The window is shown while the program is starting. It works in its own thread, because the main thread is busy
// with the loading at this time and could not draw the animation. The main window is opened as usual, behind this one.
public partial class SplashWindow : Window
{
    // Without this limit the window would only blink if the loading is fast.
    private static readonly TimeSpan s_minTime = TimeSpan.FromSeconds(2.8);
    private static readonly TimeSpan s_fadeInTime = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan s_fadeOutTime = TimeSpan.FromSeconds(0.4);

    private static volatile bool s_isProgramLoaded;

    private readonly uint _mainThreadId;
    private readonly Stopwatch _time = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };

    private bool _isLoadedShown;
    private bool _isFading;

    // Called by the main thread.
    public static void Open()
    {
        var mainThreadId = GetCurrentThreadId();

        Thread thread = new(() => Run(mainThreadId))
        {
            Name = "Splash",
            IsBackground = true
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    // Called by the main thread when the main window is ready.
    public static void OnProgramLoaded() => s_isProgramLoaded = true;

    private static void Run(uint mainThreadId)
    {
        // The program must work even if this window cannot be shown.
        try
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                Logger.LogException(e.Exception);
                dispatcher.InvokeShutdown();
            };

            new SplashWindow(mainThreadId).Show();
            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            Logger.LogException(ex);
        }
    }

    private SplashWindow(uint mainThreadId)
    {
        _mainThreadId = mainThreadId;

        InitializeComponent();

        var version = typeof(SplashWindow).Assembly.GetName().Version;
        CtlPanel.SecondText = $"Version {version.Major}.{version.Minor}.{version.Build}";

        if (SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, s_fadeInTime));
        }

        ContentRendered += (_, _) => _time.Start();
        MouseDown += (_, _) => FadeOut();

        _timer.Tick += Timer_OnTick;
        _timer.Start();

        Closed += (_, _) =>
        {
            _timer.Stop();
            Dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
        };
    }

    private void Timer_OnTick(object sender, EventArgs e)
    {
        // This window is above all the others and would hide a message about an error.
        if (IsMessageBoxOpened())
        {
            Close();
            return;
        }

        if (!s_isProgramLoaded)
        {
            return;
        }

        if (!_isLoadedShown)
        {
            _isLoadedShown = true;
            CtlPanel.MainText = "Ready";

            // The main window can be topmost too, and it was activated later than this one.
            Topmost = false;
            Topmost = true;
        }

        if (_time.Elapsed >= s_minTime)
        {
            FadeOut();
        }
    }

    private void FadeOut()
    {
        if (_isFading)
        {
            return;
        }

        _isFading = true;

        if (!SystemParameters.ClientAreaAnimation)
        {
            Close();
            return;
        }

        // The clicks must get to the main window already.
        IsHitTestVisible = false;

        DoubleAnimation animation = new(0, s_fadeOutTime);
        animation.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, animation);
    }

    private bool IsMessageBoxOpened()
    {
        var isOpened = false;

        EnumThreadWindows(_mainThreadId, (window, _) =>
        {
            StringBuilder name = new(16);
            _ = GetClassName(window, name, name.Capacity);

            isOpened = IsWindowVisible(window) && name.ToString() == "#32770"; // The system class of the dialogs.
            return !isOpened;
        }, IntPtr.Zero);

        return isOpened;
    }

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr param);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumThreadWindows(uint threadId, EnumWindowsCallback callback, IntPtr param);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int maxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);
}
