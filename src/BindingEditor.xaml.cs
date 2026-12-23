using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Contrax;

internal partial class BindingEditor : UserControl
{
    internal event Action<bool>? Finished;
    internal void Close() => Finished?.Invoke(false);
    readonly Pad pad;
    internal Bindings Result { get; }
    readonly Dictionary<int,Shape> targets = [];
    readonly List<Key> keys = [];
    int selected;
    string? capture;
    static readonly string[] Directions = ["↑ Up","← Left","↓ Down","→ Right"];
    static readonly Key[] Wasd = [Key.W,Key.A,Key.S,Key.D];
    readonly Key[] directionKeys = new Key[4];
    int direction = -1;
    static readonly Brush Cyan = Fill("#6846D9EB"), Orange = Fill("#70F48A3D"), Purple = Fill("#708C66E8");
    static readonly Brush Dark = Fill("#21212A"), Normal = Fill("#908F9E");
    static Brush Fill(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;

    public BindingEditor(Pad device, Bindings map)
    {
        InitializeComponent();
        pad = device;
        Result = new Bindings { Actions = new(map.Actions) };
        Device.Text = pad.Name;
        DrawController();
        SelectControl(0);
        PreviewKeyDown += ReadKey;
        PreviewMouseDown += ReadMouse;
        PreviewMouseWheel += (_,e) =>
        {
            if (capture != "Mouse") return;
            e.Handled = true;
            Apply(new(e.Delta > 0 ? ActionKind.ScrollUp : ActionKind.ScrollDown));
        };
    }

    void DrawController()
    {
        foreach (var c in ControllerArt.Layout(pad))
            AddControl(c.Id,c.Label,c.X,c.Y,c.Width,c.Height,c.Round);
        foreach (int i in pad.Controls.Where(i => !targets.ContainsKey(i)))
            AddControl(i,pad.Label(i),0,0,Math.Max(47,pad.Label(i).Length*8+14),32,extra:true);
    }

    void AddControl(int i,string label,double x,double y,double w,double h,bool circle=false,bool extra=false)
    {
        var host = new Grid { Width = w, Height = h };
        if (extra)
        {
            host.Margin = new(3);
            Extras.Children.Add(host);
        }
        else
        {
            Canvas.SetLeft(host,x-w/2);
            Canvas.SetTop(host,y-h/2);
            Gamepad.Children.Add(host);
        }
        Shape shape = circle ? new Ellipse() : new Rectangle { RadiusX = 6, RadiusY = 6 };
        if (i is 7 or 8)
            host.Children.Add(new Ellipse { Fill = Fill("#33333D"), IsHitTestVisible = false });
        targets[i] = shape;
        shape.Cursor = Cursors.Hand;
        host.Children.Add(shape);
        if (i == 5 && !pad.Sony)
            host.Children.Add(new System.Windows.Shapes.Path { Data = ControllerArt.Xbox, Fill = Brushes.White,
                Stretch = Stretch.Uniform, Margin = new(3), IsHitTestVisible = false });
        else host.Children.Add(new TextBlock { Text = label,
            FontSize = extra ? 14 : 12, Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false });
        ToolTipService.SetInitialShowDelay(shape,150);
        shape.MouseEnter += (_,_) => { Hover.Text = Describe(i); shape.Stroke = Brushes.White; };
        shape.MouseLeave += (_,_) => { Hover.Text = Describe(selected); Paint(i); };
        shape.MouseLeftButtonDown += (_,e) => { e.Handled = true; SelectControl(i); };
    }

    string Describe(int i)
    {
        var action = Result.Actions.GetValueOrDefault(i);
        string suffix = action?.Mode is RepeatMode.Repeat or RepeatMode.Toggle ? $"   ·   {action.Mode}" : "";
        return $"{pad.Label(i)}   ·   {action?.Name ?? "Unassigned"}{suffix}";
    }

    void Paint(int i)
    {
        var shape = targets[i];
        var action = Result.Actions.GetValueOrDefault(i);
        shape.Fill = action == null ? Dark : action.Mouse ? Orange : action.Keyboard ? Cyan : Purple;
        shape.Stroke = i == selected ? Brushes.White : Normal;
        shape.StrokeThickness = i == selected ? 2 : 1;
        shape.ToolTip = Describe(i);
    }

    internal void SelectControl(int i)
    {
        if (selected != i) ActionScroll.ScrollToHome();
        selected = i;
        foreach (int index in targets.Keys) Paint(index);
        ControlName.Text = pad.Label(i);
        var action = Result.Actions.GetValueOrDefault(i);
        Current.Text = action?.Name ?? "Unassigned";
        UnassignButton.Visibility = Result.IsRequired(i) ? Visibility.Collapsed : Visibility.Visible;
        UnassignButton.IsEnabled = action != null;
        UnassignButton.Background = action == null ? Fill("#26262D") : Fill("#CB414E");
        UnassignButton.Foreground = action == null ? Normal : Brushes.White;
        RepeatOptions.IsEnabled = action?.CanRepeat == true;
        RepeatSwitch.IsChecked = action?.Mode == RepeatMode.Repeat;
        ToggleSwitch.IsChecked = action?.Mode == RepeatMode.Toggle;
        Hover.Text = Describe(i);
        Movement.Visibility = i >= 28 ? Visibility.Visible : Visibility.Collapsed;
        MakeKeypad.Visibility = Movement.Visibility;
        MakeKeypad.Content = action?.Kind == ActionKind.Keypad ? "Edit keypad" : "Make keypad";
        string missing = Result.Missing;
        Message.Text = missing.Length > 0 ? "Required: " + missing : i >= 28
            ? "One stick must move the pointer. The other can act as a keypad."
            : "Desktop input is paused while editing.";
        Message.Foreground = missing.Length > 0 ? Brushes.Salmon : Brushes.Silver;
    }

    void ChangeMode(object sender,RoutedEventArgs e)
    {
        if (!Result.Actions.TryGetValue(selected,out var action) || !action.CanRepeat) return;
        var button = (System.Windows.Controls.Primitives.ToggleButton)sender;
        var mode = button.IsChecked != true ? RepeatMode.Normal :
            button == RepeatSwitch ? RepeatMode.Repeat : RepeatMode.Toggle;
        Result.Assign(selected,action with { Mode = mode });
        SelectControl(selected);
    }

    void Apply(Assignment? assignment)
    {
        EndCapture();
        if (assignment?.CanRepeat == true)
        {
            var old = Result.Actions.GetValueOrDefault(selected);
            var fallback = assignment.Kind is ActionKind.ScrollUp or ActionKind.ScrollDown ? RepeatMode.Repeat : RepeatMode.Normal;
            assignment = assignment with { Mode = old?.Kind == assignment.Kind ? old.Mode : fallback };
        }
        Result.Assign(selected,assignment);
        SelectControl(selected);
    }
    void Choose(object sender,RoutedEventArgs e) => Apply(new(Enum.Parse<ActionKind>((string)((Button)sender).Tag)));
    void Unassign(object sender,RoutedEventArgs e) => Apply(null);

    void Capture(object sender,RoutedEventArgs e) => BeginCapture((string)((Button)sender).Tag);
    internal void BeginCapture(string kind)
    {
        capture = kind;
        keys.Clear();
        Sequence.Text = "";
        CaptureTitle.Text = pad.Label(selected) + "   ·   " + (kind == "Key" ? "Press keys" : kind == "Mouse" ? "Custom mouse" : "Quick text");
        Instructions.Text = kind switch
        {
            "Key" => "Press the keys for your combination. Enter confirms, Esc cancels.",
            "Mouse" => "Click a mouse button or scroll the wheel in this window. Press Esc to cancel.",
            _ => "Type the exact text to send. Enter confirms, Esc cancels."
        };
        Overlay.Visibility = Visibility.Visible;
        Literal.Visibility = kind == "Text" ? Visibility.Visible : Visibility.Collapsed;
        KeypadEditor.Visibility = kind == "Keypad" ? Visibility.Visible : Visibility.Collapsed;
        if (kind == "Keypad")
        {
            CaptureTitle.Text = selected == 28 ? "Left stick keypad" : "Right stick keypad";
            var existing = Result.Actions.GetValueOrDefault(selected);
            (existing?.Kind == ActionKind.Keypad ? existing.Keys! : Wasd).CopyTo(directionKeys,0);
            ShowDirections(-1);
        }
        CaptureButtons.Visibility = kind == "Mouse" ? Visibility.Collapsed : Visibility.Visible;
        EnterKey.Visibility = kind == "Key" ? Visibility.Visible : Visibility.Collapsed;
        Literal.Text = Result.Actions.GetValueOrDefault(selected)?.Text ?? "";
        if (kind == "Text") { Literal.Focus(); Literal.SelectAll(); }
        else Overlay.Focus();
    }

    int OtherStick => selected == 28 ? 29 : 28;
    bool MovePointerToOtherStick => Result.Find(ActionKind.Pointer) == selected && !Result.Actions.ContainsKey(OtherStick);

    void ShowDirections(int active)
    {
        direction = active;
        Button[] buttons = [UpKey,LeftKey,DownKey,RightKey];
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].Content = $"{Directions[i]}   {(i == active ? "…" : Assignment.KeyName(directionKeys[i]))}";
            buttons[i].Background = Fill(i == active ? "#255961" : "#34343D");
        }
        Instructions.Text = active >= 0 ? $"Press a key for {Directions[active]}. Esc cancels this change." :
            "Click a direction, then press a key. Diagonals hold two keys." +
            (MovePointerToOtherStick ? " The other stick will control the pointer." : "");
    }

    void PickDirection(object sender,RoutedEventArgs e) => ShowDirections(int.Parse((string)((Button)sender).Tag));
    void ResetKeypad(object sender,RoutedEventArgs e)
    {
        Wasd.CopyTo(directionKeys,0);
        ShowDirections(-1);
    }

    internal void EndCapture()
    {
        capture = null;
        Overlay.Visibility = Visibility.Collapsed;
        keys.Clear();
    }
    void AddEnter(object sender,RoutedEventArgs e) => AddKey(Key.Enter);
    void AddKey(Key key)
    {
        if (keys.Count >= 10 || keys.Contains(key) || KeyInterop.VirtualKeyFromKey(key) == 0) return;
        keys.Add(key);
        Sequence.Text = string.Join(" + ",keys.Select(Assignment.KeyName));
    }
    void ReadKey(object sender,KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (capture == "Keypad" && direction >= 0)
        {
            e.Handled = true;
            if (e.IsRepeat) return;
            if (key != Key.Escape)
            {
                if (KeyInterop.VirtualKeyFromKey(key) == 0) return;
                directionKeys[direction] = key;
            }
            ShowDirections(-1);
            return;
        }
        if (key == Key.Escape)
        {
            e.Handled = true;
            if (capture != null) EndCapture();
            else Close();
            return;
        }
        if (capture == null) return;
        if (key == Key.Enter)
        {
            e.Handled = true;
            if (!e.IsRepeat) Confirm(sender,e);
        }
        else if (capture != "Text")
        {
            e.Handled = true;
            if (!e.IsRepeat && capture == "Key") AddKey(key);
        }
    }
    void ReadMouse(object sender,MouseButtonEventArgs e)
    {
        if (capture != "Mouse") return;
        e.Handled = true;
        Apply(new(e.ChangedButton switch
        {
            MouseButton.Left => ActionKind.Left, MouseButton.Right => ActionKind.Right,
            MouseButton.XButton1 => ActionKind.Mouse4, MouseButton.XButton2 => ActionKind.Mouse5,
            _ => ActionKind.Middle
        }));
    }
    void Confirm(object sender,RoutedEventArgs e)
    {
        if (capture == "Keypad")
        {
            if (MovePointerToOtherStick) Result.Assign(OtherStick,new(ActionKind.Pointer));
            Apply(new(ActionKind.Keypad,Keys:directionKeys.ToArray()));
            return;
        }
        if (capture == "Key" && keys.Count > 0) Apply(new(ActionKind.Press, Keys:keys.ToArray()));
        else if (capture == "Text" && Literal.Text.Length > 0) Apply(new(ActionKind.Text,Literal.Text));
    }
    void Cancel(object sender,RoutedEventArgs e)
    {
        if (capture != null) EndCapture();
        else Close();
    }
    void Save(object sender,RoutedEventArgs e)
    {
        if (!Result.Valid(pad)) { SelectControl(selected); return; }
        try { Result.Save(pad); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Message.Text = "Unable to save bindings in Local AppData.";
            return;
        }
        Finished?.Invoke(true);
    }
}
