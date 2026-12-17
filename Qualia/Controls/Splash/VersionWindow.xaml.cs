using Qualia.Tools;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Qualia.Controls.Splash;

// The window of the Help > Version menu. It looks like the splash window, and can be moved with the mouse.
public partial class VersionWindow : Window
{
    private static readonly TimeSpan s_fadeInTime = TimeSpan.FromSeconds(0.25);

    public VersionWindow()
    {
        InitializeComponent();

        (var version, var date) = VersionHelper.GetVersion();
        CtlPanel.MainText = $"Version {version}";
        CtlPanel.SecondText = $"Built on {date}";

        if (SystemParameters.ClientAreaAnimation)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, s_fadeInTime));
        }
    }

    private void Window_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();
}
