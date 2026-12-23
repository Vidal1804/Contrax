using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Contrax;

internal sealed class Card : Border
{
    static Brush Color(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    internal static readonly Brush Green = Color("#89DAAD");
    static readonly Brush Accent = Color("#B9A2FF"), Muted = Color("#B6B4BF");
    readonly Pad pad;
    readonly Diagram image;
    internal VibrationPanel Vibration { get; }
    internal Button TestButton { get; }
    readonly TextBlock held = Mono(), hint = Mono();
    readonly Reading lx = new("LX"), ly = new("LY"), rx = new("RX"), ry = new("RY");
    readonly Reading lt, rt;
    readonly DesktopMode mode;
    readonly Button input, keyboard;
    BindingEditor? editor;
    Sample last;
    bool first = true;
    internal Sample Current => last;
    static TextBlock Mono() => new() { FontSize = 14, LineHeight = 22,
        Foreground = Muted, TextWrapping = TextWrapping.Wrap };

    public Card(Pad device)
    {
        pad = device;
        image = new Diagram(device);
        Margin = new(0,0,0,14);
        Padding = new(22);
        CornerRadius = new(12);
        SetResourceReference(BackgroundProperty,"Panel");
        SetResourceReference(BorderBrushProperty,"Line");
        BorderThickness = new(1);
        var root = new StackPanel();
        Child = root;
        mode = new DesktopMode(device);
        mode.Changed += RefreshControls;
        root.Children.Add(new TextBlock { Text = pad.Name, FontSize = 19,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        Vibration = new(device) { Visibility = Visibility.Collapsed };
        var grid = new Grid { Margin = new(0,18,0,0) };
        grid.ColumnDefinitions.Add(new() { Width = new(55, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new() { Width = new(45, GridUnitType.Star) });
        root.Children.Add(grid);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0,0,18,0) };
        grid.Children.Add(left);
        left.Children.Add(new Viewbox { Child = image, MaxHeight = 288 });
        lt = new(device.Sony ? "L2" : "LT", true);
        rt = new(device.Sony ? "R2" : "RT", true);
        var readings = new Grid { MaxWidth = 390, Margin = new(0,6,0,4) };
        for (int i = 0; i < 4; i++) readings.ColumnDefinitions.Add(new());
        readings.RowDefinitions.Add(new());
        readings.RowDefinitions.Add(new());
        void Place(Reading reading, int column, int row = 0)
        {
            Grid.SetColumn(reading,column);
            Grid.SetRow(reading,row);
            Grid.SetColumnSpan(reading,row == 0 ? 1 : 2);
            readings.Children.Add(reading);
        }
        Place(lx,0);
        Place(ly,1);
        Place(rx,2);
        Place(ry,3);
        Place(lt,0,1);
        Place(rt,2,1);
        left.Children.Add(readings);
        held.TextAlignment = TextAlignment.Center;
        held.SetResourceReference(TextBlock.ForegroundProperty,"Violet");
        left.Children.Add(held);
        var right = new StackPanel { Margin = new(18,0,0,0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 340 };
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        Button ActionButton(string label, Action click)
        {
            var button = new Button { Content = label, Height = 46, Margin = new(0,5,0,5) };
            button.SetResourceReference(Button.BackgroundProperty,"Control");
            button.SetResourceReference(Button.ForegroundProperty,"Ink");
            button.Click += (_, _) => click();
            right.Children.Add(button);
            return button;
        }
        input = ActionButton("Input Mode", () => mode.SetEnabled(!mode.Enabled));
        ActionButton("Change Keybinds", Edit);
        keyboard = ActionButton("Show Keyboard", mode.ToggleKeyboard);
        TestButton = ActionButton("Test vibration", ToggleTest);
        hint.TextAlignment = TextAlignment.Center;
        hint.Margin = new(0,10,0,0);
        hint.SetResourceReference(TextBlock.ForegroundProperty,"Danger");
        right.Children.Add(hint);
        right.Children.Add(Vibration);
        RefreshControls();
    }

    void RefreshControls()
    {
        input.Content = mode.Enabled ? "Input Mode   •   On" : "Input Mode   •   Off";
        if (mode.Enabled)
        {
            input.Background = Green;
            input.Foreground = Color("#1B142B");
        }
        else
        {
            input.SetResourceReference(Button.BackgroundProperty,"Primary");
            input.SetResourceReference(Button.ForegroundProperty,"OnPrimary");
        }
        keyboard.Content = mode.Keyboard != null ? "Hide Keyboard" : "Show Keyboard";
        hint.Text = mode.Error ?? "";
        hint.Visibility = mode.Error == null ? Visibility.Collapsed : Visibility.Visible;
    }

    void ToggleTest()
    {
        bool open = Vibration.Visibility == Visibility.Collapsed;
        Vibration.SetOpen(open);
        TestButton.Content = open ? "Close test" : "Test vibration";
    }

    internal void Edit()
    {
        if (Window.GetWindow(this) is not MainWindow window || editor != null) return;
        bool resume = mode.Enabled;
        mode.SetEnabled(false);
        if (Vibration.Visibility == Visibility.Visible) ToggleTest();
        editor = new BindingEditor(pad, mode.Map);
        editor.Finished += saved =>
        {
            if (saved) mode.Map = editor.Result;
            editor = null;
            if (!stopped) mode.SetEnabled(resume);
        };
        window.ShowEditor(editor);
    }

    bool stopped;
    internal void Shutdown()
    {
        stopped = true;
        mode.SetEnabled(false);
        editor?.Close();
    }

    public void Update(Sample s)
    {
        Vibration.Tick();
        mode.Update(s);
        bool changed = first || s != last;
        if (first || last.Buttons != s.Buttons)
        {
            List<string> active = [];
            for (int i = 0; i < pad.Keys.Length; i++)
            {
                if (s.Down(i)) active.Add(pad.Keys[i]);
            }
            held.Text = active.Count > 0 ? string.Join(" + ", active) : "No buttons held";
        }
        if (changed)
        {
            image.State = s;
            image.InvalidateVisual();
            lx.Set(s.LX);
            ly.Set(s.LY);
            rx.Set(s.RX);
            ry.Set(s.RY);
            lt.Set(s.LT);
            rt.Set(s.RT);
            last = s;
            first = false;
        }
    }

    sealed class Reading : Border
    {
        readonly TextBlock value = new() { FontSize = 14, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right };
        readonly ScaleTransform? fill;
        int? previous;

        public Reading(string label, bool trigger = false)
        {
            Height = 32;
            Margin = new(3);
            CornerRadius = new(7);
            BorderThickness = new(1);
            SetResourceReference(BackgroundProperty,"Inset");
            SetResourceReference(BorderBrushProperty,"Line");
            var layers = new Grid();
            Child = layers;
            if (trigger)
            {
                fill = new ScaleTransform(0,1);
                var bar = new Border { CornerRadius = new(6), Opacity = .32, RenderTransform = fill };
                bar.SetResourceReference(BackgroundProperty,"Primary");
                layers.Children.Add(bar);
            }
            var text = new Grid { Margin = new(8,0,8,0), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
            value.SetResourceReference(TextBlock.ForegroundProperty,"Ink");
            text.Children.Add(name);
            text.Children.Add(value);
            layers.Children.Add(text);
            Set(0);
        }

        public void Set(int number)
        {
            if (number == previous) return;
            previous = number;
            value.Text = fill == null ? number.ToString() : $"{number}%";
            if (fill != null) fill.ScaleX = number / 100d;
        }
    }

    sealed class Diagram : FrameworkElement
    {
        readonly ControllerArt.Control[] controls;
        internal Sample State;
        static readonly Pen Outline = new(Color("#777483"), 1.5);
        static readonly Brush Dark = Color("#211F29"), Body = Color("#393741");
        public Diagram(Pad device) { controls = ControllerArt.Layout(device); Width = 420; Height = 318; }

        protected override void OnRender(DrawingContext dc)
        {
            var s = State;
            void Label(string text, double x, double y, bool active)
            {
                var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(ControllerArt.Font,FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),
                    13, active ? Dark : Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(ft, new(x-ft.Width/2, y-ft.Height/2));
            }
            dc.DrawGeometry(Body,Outline,ControllerArt.Shell);
            foreach (var c in controls)
            {
                bool active = c.Id < 28 && s.Down(c.Id);
                var fill = active ? Accent : Dark;
                if (c.Id is 7 or 8)
                {
                    var (dx,dy) = c.Id == 7 ? (s.LX,s.LY) : (s.RX,s.RY);
                    dc.DrawEllipse(active ? Accent : Body,new Pen(dx != 0 || dy != 0 ? Accent : Muted,2),
                        new(c.X+dx*.115,c.Y+dy*.115),17,17);
                    continue;
                }
                if (c.Round)
                    dc.DrawEllipse(fill, Outline,new(c.X,c.Y),c.Width/2.0,c.Height/2.0);
                else
                {
                    Rect rect = new(c.X-c.Width/2.0,c.Y-c.Height/2.0,c.Width,c.Height);
                    if (c.Id is 26 or 27)
                    {
                        dc.DrawRoundedRectangle(Dark,Outline,rect,6,6);
                        int pressure = c.Id == 26 ? s.LT : s.RT;
                        rect.Width *= pressure/100.0;
                        active = pressure > 50;
                        dc.DrawRoundedRectangle(Accent,null,rect,6,6);
                    }
                    else dc.DrawRoundedRectangle(fill,Outline,rect,6,6);
                }
                if (c.Id == 5 && c.Label == "")
                {
                    dc.PushTransform(new TranslateTransform(c.X-14,c.Y-14));
                    dc.PushTransform(new ScaleTransform(28d/24,28d/24));
                    dc.DrawGeometry(active ? Dark : Brushes.White,null,ControllerArt.Xbox);
                    dc.Pop();
                    dc.Pop();
                }
                else if (c.Label.Length > 0) Label(c.Label,c.X,c.Y,active);
            }
        }
    }
}
