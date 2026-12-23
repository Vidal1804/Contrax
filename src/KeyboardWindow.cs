using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Contrax;

internal sealed class KeyboardWindow : Window
{
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] static extern nint SetWindowLongPtrW(nint hwnd, int index, nint value);
    readonly IOutput output;
    readonly TextBlock status = new() { Foreground = Brushes.LightGray, FontSize = 14 };
    readonly List<Button[]> rows = [];
    readonly string instructions;
    const double Unit = 52, Gap = 16;
    int row = 1, col = 1, direction;
    double columnX = Unit * 2;
    long repeatAt;
    bool shift;
    bool caps;
    static readonly Brush Purple = new SolidColorBrush(Color.FromRgb(185,162,255));
    static readonly Brush Surface = new SolidColorBrush(Color.FromRgb(49,48,56));
    internal static bool Reserved(int index) => index is >= 0 and <= 3 or 28 or >= 11 and <= 14;
    internal string Selected => Value(rows[row][col]);

    public KeyboardWindow(Pad pad, Bindings map, IOutput sink)
    {
        output = sink;
        Title = "Contrax keyboard";
        FontFamily = ControllerArt.Font;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(24,24,27));
        var area = SystemParameters.WorkArea;
        Width = Math.Min(19 * Unit + Gap + 34,area.Width);
        Height = Math.Min(368,area.Height);
        Left = area.Left + (area.Width - Width)/2;
        Top = area.Bottom - Height - 12;
        var body = new StackPanel { Width = 19 * Unit + Gap };
        Content = new Border { Child = new Viewbox { Child = body }, Padding = new(16), Background = Background,
            BorderThickness = new(1), BorderBrush = Surface };
        var header = new DockPanel { Margin = new(4,0,4,10) };
        var close = new Button { Width = 34, Height = 34, ToolTip = "Close keyboard",
            Style = (Style)Application.Current.MainWindow.FindResource("KeyboardClose"),
            Background = Surface, Focusable = false, Cursor = Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(close,"Close keyboard");
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close,Dock.Right);
        header.Children.Add(close);
        instructions = $"D-pad / L-stick  Move     {pad.Label(0)}  Select     {pad.Label(1)}  Backspace     {pad.Label(2)}  Space     {pad.Label(3)}  Clear all";
        status.Text = instructions;
        status.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(status);
        body.Children.Add(header);
        AddRow(body, "",0,"`1234567890-=","Backspace",2,"!@#$");
        AddRow(body, "Tab",1.5,"qwertyuiop[]","\\",1.5,"%^&*");
        AddRow(body, "Caps Lock",1.75,"asdfghjkl;'","Enter",2.25,"()_+");
        AddRow(body, "Shift",2.25,"zxcvbnm,./","Shift",2.75,"{}:;");
        AddKeys(body,[("Clear",1.5),("Home",1.25),("End",1.25),("Space",6),("←",1),("↑",1),("↓",1),("→",1),("Done",1)],"<>?\"");
        body.Children.Add(new TextBlock { Foreground = Brushes.Silver, Margin = new(5,9,0,0),
            Text = "Focus a text field in another app.  " +
              (Reserved(map.Show) ? "Select Done to close." : $"{pad.Label(map.Show)} or Done closes the keyboard.") });
        PaintKeys();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        // WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW keep the destination app focused.
        SetWindowLongPtrW(hwnd,-20,GetWindowLongPtrW(hwnd,-20) | 0x08000080);
        HwndSource.FromHwnd(hwnd)?.AddHook(NoActivate);
    }

    static nint NoActivate(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        if (message != 0x21) return 0;
        handled = true;
        return 3; // WM_MOUSEACTIVATE: MA_NOACTIVATE
    }

    void AddRow(Panel body, string first, double leading, string letters, string last, double trailing, string symbols)
    {
        List<(string,double)> keys = [];
        if (leading > 0) keys.Add((first,leading));
        keys.AddRange(letters.Select(ch => (ch.ToString(),1d)));
        keys.Add((last,trailing));
        AddKeys(body,keys,symbols);
    }

    void AddKeys(Panel body, List<(string Label,double Size)> keys, string symbols)
    {
        int r = rows.Count;
        var grid = new StackPanel { Orientation = Orientation.Horizontal };
        int split = keys.Count;
        keys.AddRange(symbols.Select(ch => (ch.ToString(),1d)));
        var buttons = new Button[keys.Count];
        rows.Add(buttons);
        body.Children.Add(grid);
        for (int i = 0; i < keys.Count; i++)
        {
            int c = i;
            var (label,size) = keys[i];
            var button = buttons[i] = new Button
            {
                Tag = label, Width = size * Unit - 6, Height = Unit - 6,
                Margin = new(i == split ? Gap+3 : 3,3,3,3),
                Style = (Style)Application.Current.MainWindow.FindResource("KeyboardKey"),
                FontSize = label.Length > 1 ? 13 : 18, FontWeight = FontWeights.Medium,
                Focusable = false, Cursor = Cursors.Hand
            };
            if (i >= split) symbolKeys.Add(button);
            button.Click += (_, _) => { row = r; col = c; columnX = Center(r,c); PaintKeys(); Select(); };
            grid.Children.Add(button);
        }
    }

    double Center(int r,int c)
    {
        double x = 0;
        for (int i = 0; i < c; i++)
        {
            var key = rows[r][i];
            x += key.Width + key.Margin.Left + key.Margin.Right;
        }
        return x + rows[r][c].Margin.Left + rows[r][c].Width/2;
    }

    string Value(Button button)
    {
        string label = (string)button.Tag;
        if (label.Length != 1) return label;
        if (char.IsLetter(label[0])) return shift ^ caps ? label.ToUpperInvariant() : label;
        const string plain = "`1234567890-=[]\\;',./";
        const string shifted = "~!@#$%^&*()_+{}|:\"<>?";
        int index = plain.IndexOf(label[0]);
        return shift && index >= 0 && !symbolKeys.Contains(button) ? shifted[index].ToString() : label;
    }

    readonly HashSet<Button> symbolKeys = [];
    void PaintKeys()
    {
        for (int r = 0; r < rows.Count; r++)
        for (int c = 0; c < rows[r].Length; c++)
        {
            var b = rows[r][c];
            var label = (string)b.Tag;
            b.Content = label.Length == 1 ? Value(b).ToUpperInvariant() : label;
            bool selected = r == row && c == col;
            bool active = shift && label == "Shift" || caps && label == "Caps Lock";
            b.Background = selected ? Purple : symbolKeys.Contains(b) ? Keypad : label.Length > 1 ? Modifier : Surface;
            b.Foreground = selected ? Brushes.Black : active || symbolKeys.Contains(b) ? Purple : Brushes.WhiteSmoke;
        }
    }

    static readonly Brush Keypad = new SolidColorBrush(Color.FromRgb(55,49,72));
    static readonly Brush Modifier = new SolidColorBrush(Color.FromRgb(65,64,73));

    void Report(bool sent) => status.Text = sent ? instructions : "Select a text field in another app, then try again.";
    void Select()
    {
        switch (Selected)
        {
            case "Done": Close(); break;
            case "Shift": shift = !shift; PaintKeys(); break;
            case "Caps Lock": caps = !caps; PaintKeys(); break;
            case "Tab": Report(output.Tap(Key.Tab)); break;
            case "Home": Report(output.Tap(Key.Home)); break;
            case "End": Report(output.Tap(Key.End)); break;
            case "←": Report(output.Tap(Key.Left)); break;
            case "↑": Report(output.Tap(Key.Up)); break;
            case "↓": Report(output.Tap(Key.Down)); break;
            case "→": Report(output.Tap(Key.Right)); break;
            case "Space": Report(output.Text(" ")); break;
            case "Backspace": Report(output.Tap(Key.Back)); break;
            case "Enter": Report(output.Tap(Key.Enter)); break;
            case "Clear": Report(output.Clear()); break;
            default:
                Report(output.Text(Selected));
                if (shift) { shift = false; PaintKeys(); }
                break;
        }
    }

    public void Update(Sample s, Sample previous, long now)
    {
        int dir = s.Down(11) ? 1 : s.Down(12) ? 2 : s.Down(13) ? 3 : s.Down(14) ? 4 :
            Math.Max(Math.Abs(s.LX), Math.Abs(s.LY)) < 50 ? 0 :
            Math.Abs(s.LX) > Math.Abs(s.LY) ? (s.LX < 0 ? 3 : 4) : (s.LY < 0 ? 1 : 2);
        if (dir != 0 && (dir != direction || now >= repeatAt))
        {
            repeatAt = now + (dir == direction ? 115 : 370);
            int width = rows[row].Length;
            if (dir <= 2)
            {
                row = (row + (dir == 1 ? -1 : 1) + rows.Count) % rows.Count;
                col = Enumerable.Range(0,rows[row].Length).MinBy(i => Math.Abs(Center(row,i) - columnX));
            }
            else
            {
                col = (col + (dir == 3 ? -1 : 1) + width) % width;
                columnX = Center(row,col);
            }
            PaintKeys();
        }
        direction = dir;
        if (s.Down(0) && !previous.Down(0)) Select();
        else if (s.Down(1) && !previous.Down(1)) Report(output.Tap(Key.Back));
        else if (s.Down(2) && !previous.Down(2)) Report(output.Text(" "));
        else if (s.Down(3) && !previous.Down(3)) Report(output.Clear());
    }
}
