using System.Windows;
using System.Windows.Threading;

namespace PrompterScroller.App;

public partial class SpeedWindow : Window
{
    private readonly DispatcherTimer _hideTimer;

    public SpeedWindow()
    {
        InitializeComponent();

        _hideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _hideTimer.Tick += HideTimer_Tick;
        Closed += (_, _) => _hideTimer.Stop();
    }

    public void ShowSpeed(double speedPixelsPerSecond)
    {
        SpeedValueText.Text = $"{speedPixelsPerSecond:0} px/sec";
        if (!IsVisible)
        {
            const double screenMargin = 24;
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Left + screenMargin;
            Top = workArea.Top + screenMargin;
            Show();
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void HideTimer_Tick(object? sender, EventArgs e)
    {
        _hideTimer.Stop();
        Hide();
    }
}
