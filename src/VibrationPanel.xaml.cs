using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Contrax;

internal partial class VibrationPanel : UserControl
{
    readonly Pad pad;
    long started, next;
    int pattern;

    internal VibrationPanel(Pad device)
    {
        pad = device;
        InitializeComponent();
        Patterns.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, e) =>
        {
            pattern = Patterns.Children.IndexOf((RadioButton)e.OriginalSource);
            started = Environment.TickCount64;
            next = 0;
        }));
        Intensity.ValueChanged += (_, _) => next = 0;
    }

    internal void SetOpen(bool open)
    {
        if (!open) Switch.IsChecked = false;
        Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }

    void Start(object sender, RoutedEventArgs e)
    {
        StateLabel.Text = "On";
        started = Environment.TickCount64;
        next = 0;
        Tick();
    }

    void Stop(object sender, RoutedEventArgs e)
    {
        pad.Rumble(0, 0);
        StateLabel.Text = "Off";
    }

    internal void Tick()
    {
        if (Switch.IsChecked != true) return;
        long now = Environment.TickCount64;
        if (now < next) return;
        next = now + 32;
        var (low, high) = Levels(pattern, now - started, Intensity.Value);
        if (!pad.Rumble(low, high))
        {
            Switch.IsChecked = false;
            StateLabel.Text = "Vibration unavailable on this connection";
        }
    }

    internal static (ushort Low, ushort High) Levels(int pattern, long ms, double intensity)
    {
        double scale = ushort.MaxValue * intensity / 100;
        double level = pattern switch
        {
            1 => ms % 800 < 400 ? 1 : 0,
            2 => (ms % 1100) switch
            {
                < 130 => 1,
                >= 230 and < 380 => .65,
                _ => 0
            },
            3 => .5 + .5 * Math.Cos(ms * Math.PI / 1000),
            _ => 1
        };
        ushort strength = (ushort)Math.Round(scale * level);
        if (pattern == 4)
            return ms % 1000 < 500 ? (strength, (ushort)0) : ((ushort)0, strength);
        return (strength, strength);
    }
}
