using System.Windows.Controls;

namespace Qualia.Controls.Splash;

// The common content of the splash and version windows: the animated network, the name of the program and two lines of text.
public partial class SplashPanel : UserControl
{
    public string MainText
    {
        get => CtlMainText.Text;
        set => CtlMainText.Text = value;
    }

    public string SecondText
    {
        get => CtlSecondText.Text;
        set => CtlSecondText.Text = value;
    }

    public SplashPanel()
    {
        InitializeComponent();
    }
}
