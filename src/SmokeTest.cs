using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;

namespace Contrax;

internal static class SmokeTest
{
    // SDL_VirtualJoystickDesc, SDL 3.4 x64. Unused callback pointers stay null.
    [StructLayout(LayoutKind.Explicit, Size = 136)]
    struct Descriptor
    {
        [FieldOffset(0)] public uint Version;
        [FieldOffset(4)] public ushort Type;
        [FieldOffset(8)] public ushort Vendor;
        [FieldOffset(10)] public ushort Product;
        [FieldOffset(12)] public ushort Axes;
        [FieldOffset(14)] public ushort Buttons;
        [FieldOffset(88)] public nint Rumble;
    }

    delegate byte MotorCallback(nint data, ushort low, ushort high);
    static (ushort Low, ushort High) motors;
    static readonly MotorCallback callback = (_, low, high) =>
    {
        motors = (low, high);
        return 1;
    };

    [DllImport("SDL3.dll")] static extern uint SDL_AttachVirtualJoystick(ref Descriptor desc);
    [DllImport("SDL3.dll")] static extern byte SDL_DetachVirtualJoystick(uint id);
    [DllImport("SDL3.dll")] static extern nint SDL_GetJoystickFromID(uint id);
    [DllImport("SDL3.dll")] static extern byte SDL_SetJoystickVirtualButton(nint joy, int button, byte down);
    [DllImport("SDL3.dll")] static extern byte SDL_SetJoystickVirtualAxis(nint joy, int axis, short value);

    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
    }

    sealed class Output : IOutput
    {
        internal List<string> Events = [];
        bool Add(string text) { Events.Add(text); return true; }
        public bool Move(int x,int y) => Add($"move {x} {y}");
        public bool Mouse(int button,bool down) => Add($"{button}:{down}");
        public bool Scroll(int steps) => Add($"wheel {steps}");
        public bool Combo(Key[] keys) => Add(string.Join("+",keys));
        public bool Tap(Key key) => Add(key.ToString());
        public bool Hold(Key key,bool down) => Add($"{key}:{down}");
        public bool Clear() => Add("clear");
        public bool Text(string value) => Add(value);
    }

    static void CheckDesktop(Pad pad)
    {
        var sink = new Output();
        var mode = new DesktopMode(pad,sink) { Map = new() };
        var demo = new Bindings();
        demo.Assign(0,new(ActionKind.Text,"Hello!"));
        demo.Assign(2,new(ActionKind.Press,Keys:[Key.LeftCtrl,Key.C]));
        demo.Assign(11,new(ActionKind.ScrollUp));
        demo.Assign(12,new(ActionKind.ScrollDown));
        demo.Assign(7,new(ActionKind.Press,Keys:[Key.Space]));
        var editor = new BindingEditor(pad,demo);
        var host = new MainWindow(testing:true);
        host.ShowEditor(editor);
        void LayoutEditor() => Layout(host.FrameRoot,1080,784);
        Check(host.Dashboard.Visibility == Visibility.Collapsed && host.EditorHost.Content == editor,"Inline editor");
        foreach (int required in new[] { 6,9,10,29 })
        {
            editor.SelectControl(required);
            Check(editor.UnassignButton.Visibility == Visibility.Collapsed,"Required action can be unassigned");
        }
        editor.SelectControl(1);
        Check(!editor.UnassignButton.IsEnabled && !editor.RepeatOptions.IsEnabled,"Unassigned control");
        editor.SelectControl(2);
        void Switch(System.Windows.Controls.Primitives.ToggleButton button)
        {
            button.IsChecked = !button.IsChecked;
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        Switch(editor.ToggleSwitch);
        Check(editor.Result.Actions[2].Mode == RepeatMode.Toggle && editor.RepeatSwitch.IsChecked == false,"Toggle setting");
        Switch(editor.RepeatSwitch);
        Check(editor.Result.Actions[2].Mode == RepeatMode.Repeat && editor.ToggleSwitch.IsChecked == false,"Repeat setting");
        Check(editor.UnassignButton.IsEnabled && editor.UnassignButton.Visibility == Visibility.Visible,"Optional action removal");
        LayoutEditor();
        Switch(editor.RepeatSwitch);
        Check(editor.Result.Actions[2].Mode == RepeatMode.Normal,"Clear repeat mode");
        editor.SelectControl(29);
        LayoutEditor();
        host.ShowActivated = false;
        host.Show();
        host.UpdateLayout();
        void Stroke(Key key) => editor.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
            PresentationSource.FromVisual(editor),0,key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        void PickStick(double x)
        {
            var shape = (UIElement)editor.Gamepad.InputHitTest(new Point(x,176));
            shape.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left)
                { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }
        PickStick(260);
        Check(editor.ControlName.Text == pad.Label(8),"Stick click hit test");
        editor.BeginCapture("Mouse");
        Stroke(Key.Escape);
        Check(!editor.Result.Actions.ContainsKey(8) && !editor.Overlay.IsVisible,"Cancel capture");
        editor.BeginCapture("Mouse");
        editor.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.XButton2)
            { RoutedEvent = Mouse.PreviewMouseDownEvent });
        Check(editor.Result.Actions[8].Kind == ActionKind.Mouse5,"Side button capture");
        PickStick(283);
        Check(editor.ControlName.Text == pad.Label(29),"Stick movement hit test");
        void Click(System.Windows.Controls.Button button) =>
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Click(editor.MakeKeypad);
        LayoutEditor();
        Stroke(Key.Enter);
        Check(editor.Result.LeftStick && editor.Result.Actions[29].Keys!.SequenceEqual([Key.W,Key.A,Key.S,Key.D]),
            "Default stick keypad or pointer reassignment");
        Click(editor.MakeKeypad);
        Click(editor.UpKey); Stroke(Key.Up);
        Click(editor.DownKey); Stroke(Key.Down);
        Click(editor.LeftKey); Stroke(Key.Left);
        Click(editor.RightKey); Stroke(Key.Right);
        Stroke(Key.Enter);
        Check(editor.Result.Actions[29].Keys!.SequenceEqual([Key.Up,Key.Left,Key.Down,Key.Right]) &&
            editor.Result.Actions[8].Kind == ActionKind.Mouse5,"Editing keypad changed stick click");
        LayoutEditor();
        editor.SelectControl(1);
        editor.BeginCapture("Key");
        Stroke(Key.LeftCtrl);
        Stroke(Key.LeftShift);
        Stroke(Key.V);
        Stroke(Key.Enter);
        Check(editor.Result.Actions[1].Keys!.SequenceEqual([Key.LeftCtrl,Key.LeftShift,Key.V]),"Capture combination");
        Check(!demo.Actions.ContainsKey(1),"Editing should not change active bindings");
        editor.Close();
        Check(host.EditorHost.Content == null && host.Dashboard.Visibility == Visibility.Visible,"Return to dashboard");
        Click(host.SizeButton);
        Check(host.WindowState == WindowState.Maximized,"Maximize");
        Click(host.SizeButton);
        Check(host.WindowState == WindowState.Normal,"Restore");
        Click(host.MinButton);
        Check(host.WindowState == WindowState.Minimized,"Minimize");
        host.WindowState = WindowState.Normal;
        Click(host.CloseButton);
        Check(!host.IsVisible,"Close");
        string path = Path.GetTempFileName();
        try
        {
            demo.Assign(28,new(ActionKind.Pointer));
            demo.Assign(29,editor.Result.Actions[29]);
            demo.Assign(4,new(ActionKind.Show));
            demo.Assign(12,new(ActionKind.Text,"Good morning 🌞",Mode:RepeatMode.Toggle));
            demo.SaveTo(path);
            var loaded = Bindings.LoadFrom(pad,path);
            Check(loaded.LeftStick && loaded.Actions[29].Keys!.SequenceEqual([Key.Up,Key.Left,Key.Down,Key.Right]) &&
                loaded.Show == 4 && loaded.Actions[0] == demo.Actions[0] &&
                loaded.Actions[2].Keys!.SequenceEqual([Key.LeftCtrl,Key.C]) && loaded.Actions[12] == demo.Actions[12],
                "Saved bindings did not round-trip");
            File.WriteAllText(path,"""{"LeftStick":true,"Show":4,"Shortcuts":{"0":{"Text":"Hi","Key":0}}}""");
            var old = Bindings.LoadFrom(pad,path);
            Check(old.LeftStick && old.Show == 4 && old.Disable == null && old.Actions[0].Text == "Hi","Previous profile");
        }
        finally { File.Delete(path); }
        demo.Assign(4,new(ActionKind.Left));
        Check(!demo.Valid(pad),"Conflicting control accepted");
        mode.Map.Assign(2,new(ActionKind.Text,"Hi 世界!"));
        mode.Map.Assign(11,new(ActionKind.Press,Keys:[Key.Tab]));
        long time = 0;
        void Frame(uint buttons, int lx = 0, int rx = 0) =>
            mode.Update(new(buttons,lx,0,rx,0,0,0), time += 20);
        Frame(4);
        Frame(0);
        Check(sink.Events.Count == 0,"Disabled input");
        mode.SetEnabled(true);
        mode.Map.Assign(28,new(ActionKind.Keypad,Keys:[Key.W,Key.A,Key.S,Key.D]));
        void Tilt(int x,int y) => mode.Update(new(0,x,y,0,0,0,0),time+=20);
        Tilt(0,-90); Tilt(0,-90); Tilt(70,-70); Tilt(80,0); Tilt(35,0); Tilt(0,0);
        Check(sink.Events.SequenceEqual(["W:True","D:True","W:False","D:False"]),"Keypad diagonal, hold and center");
        sink.Events.Clear();
        Tilt(-90,0); mode.SetEnabled(false); mode.SetEnabled(true);
        Check(sink.Events.SequenceEqual(["A:True","A:False"]),"Keypad release on disable");
        sink.Events.Clear();
        mode.Map.Assign(28,new(ActionKind.Pointer));
        mode.Map.Assign(29,editor.Result.Actions[29]);
        Frame(0,rx:90); Frame(0);
        Check(sink.Events.SequenceEqual(["Right:True","Right:False"]),"Right stick custom keypad");
        mode.Map.Assign(29,new(ActionKind.Pointer));
        sink.Events.Clear();
        mode.Map.Assign(0,new(ActionKind.Press,Keys:[Key.Space],Mode:RepeatMode.Repeat));
        mode.Map.Assign(1,new(ActionKind.Text,"T",Mode:RepeatMode.Toggle));
        Frame(1); Frame(1); time += 350; Frame(1); Frame(0); time += 400; Frame(0);
        Frame(2); Frame(0); time += 350; Frame(0); Frame(2); Frame(0); time += 400; Frame(0);
        Check(sink.Events.SequenceEqual(["Space","Space","T","T"]),"Repeat and toggle timing");
        sink.Events.Clear();
        mode.Map.Assign(9,new(ActionKind.Left,Mode:RepeatMode.Toggle));
        Frame(512); Frame(0); time += 400; Frame(0); Frame(512); Frame(0); time += 400; Frame(0);
        Check(sink.Events.SequenceEqual(["1:True","1:False","1:True","1:False"]),"Repeated clicks");
        sink.Events.Clear();
        mode.Map.Assign(9,new(ActionKind.Left,Mode:RepeatMode.Repeat));
        Frame(512); time+=100; Frame(512); time+=400; Frame(512); Frame(0); time+=400; Frame(0);
        Check(sink.Events.SequenceEqual(["1:True","1:False","1:True","1:False"]),"Held clicks");
        sink.Events.Clear();
        mode.Map.Assign(9,new(ActionKind.Left));
        mode.Map.Assign(12,new(ActionKind.ScrollDown,Mode:RepeatMode.Toggle));
        Frame(4096); Frame(0); time += 400; Frame(0);
        mode.SetEnabled(false); mode.SetEnabled(true); time+=400; Frame(0);
        Check(sink.Events.SequenceEqual(["wheel -1","wheel -1"]),"Toggle did not reset");
        sink.Events.Clear();
        Frame(512); Frame(1536); Frame(1024); Frame(0);
        Frame(512); Frame(0); Frame(1024); Frame(0);
        Check(sink.Events.SequenceEqual(["3:True","3:False","1:True","1:False","2:True","2:False"]),"Click chord");
        sink.Events.Clear();
        Frame(4); Frame(4); Frame(0); Frame(2048); Frame(0,rx:100);
        Check(sink.Events.SequenceEqual(["Hi 世界!","Tab","move 19 0"]),"Text, key and pointer");
        sink.Events.Clear();
        mode.Map.Assign(0,new(ActionKind.Press,Keys:[Key.LeftCtrl,Key.C]));
        mode.Map.Assign(1,new(ActionKind.Middle));
        mode.Map.Assign(12,new(ActionKind.ScrollDown));
        mode.Map.Assign(7,new(ActionKind.Mouse4));
        mode.Map.Assign(28,new(ActionKind.Wheel));
        Frame(1); Frame(2); Frame(0); Frame(4096); Frame(128); Frame(0);
        mode.Update(new(0,0,-80,0,0,0,0),time+=20);
        Check(sink.Events.SequenceEqual(["LeftCtrl+C","3:True","3:False","wheel -1","4:True","4:False","wheel 1"]),
            string.Join(",",sink.Events));
        sink.Events.Clear();
        Frame(64); Frame(0);
        var keyboard = mode.Keyboard ?? throw new Exception("Keyboard missing");
        Frame(16384); Frame(0); Frame(1); Frame(0); Frame(0,lx:100); Frame(1); Frame(0);
        Frame(4); Frame(4); Frame(0); Frame(2); Frame(0); Frame(8); Frame(0);
        Check(sink.Events.SequenceEqual(["w","e"," ","Back","clear"]),string.Join(",",sink.Events));
        Layout((FrameworkElement)keyboard.Content,(int)keyboard.Width,(int)keyboard.Height);
        for (int i = 0; i < 10; i++) { Frame(16384); Frame(0); }
        Check(keyboard.Selected == "\\","Last QWERTY key");
        Frame(16384); Frame(0); Frame(1); Frame(0);
        Check(sink.Events.Last() == "%","Symbol keypad");
        Frame(64); Frame(0);
        Check(mode.Keyboard == null,"Menu failed to close keyboard");
        Frame(512); time += 100; Frame(512);
        Frame(16);
        Check(sink.Events.TakeLast(2).SequenceEqual(["1:True","1:False"]),"Drag release");
        Check(mode.Enabled && mode.Prompt != null,"Select must ask for confirmation");
        Layout((FrameworkElement)mode.Prompt!.Content,410,178);
        Frame(0); Frame(2); Frame(0);
        Check(mode.Enabled && mode.Prompt == null,"Cancel must leave Input Mode on");
        Frame(16); Frame(0); Frame(1);
        Check(!mode.Enabled && mode.Prompt == null,"Confirm must turn off Input Mode");
        Frame(0); Frame(16); Frame(0);
        Check(!mode.Enabled,"Select must never turn on Input Mode");
        mode.SetEnabled(true);
        Frame(64); Frame(0); Frame(16); Frame(0); Frame(1);
        Check(!mode.Enabled && mode.Keyboard == null,"Select while typing");
    }

    static uint Attach(ushort vendor, ushort product)
    {
        var desc = new Descriptor { Version = 136, Type = 1, Vendor = vendor, Product = product, Axes = 6, Buttons = 21 };
        if (vendor == 0x054c) desc.Rumble = Marshal.GetFunctionPointerForDelegate(callback);
        var id = SDL_AttachVirtualJoystick(ref desc);
        if (id == 0) throw Sdl.Error();
        return id;
    }

    static void Layout(FrameworkElement element, int width, int height)
    {
        element.Measure(new(width,height));
        element.Arrange(new Rect(0,0,width,height));
        element.UpdateLayout();
    }

    internal static int Run()
    {
        try
        {
            var window = new MainWindow(testing:true);
            var admin = MainWindow.AdminStartInfo();
            Check(admin.UseShellExecute && admin.Verb == "runas" && admin.FileName == Environment.ProcessPath &&
                admin.WorkingDirectory == AppContext.BaseDirectory, "Incorrect elevation command");
            Check((window.AdminButton.Visibility == Visibility.Collapsed) == IsUserAnAdmin(), "Admin button visibility");
            var tip = (System.Windows.Controls.ToolTip)window.AdminButton.ToolTip;
            Layout(tip,344,172);
            Check(Fonts.GetFontFamilies(new Uri("pack://application:,,,/"),"./Fonts/")
                .Any(f => f.FamilyNames.Values.Contains("Giphurs")),"Missing embedded Giphurs family");
            var root = (System.Windows.Controls.Grid)window.Content;
            root.Background = window.Background;
            Layout(root,1040,700);
            using var monitor = new Monitor();
            Dictionary<uint,Card> cards = [];
            Dictionary<uint,Pad> devices = [];
            monitor.Connected += p => { devices.Add(p.Id,p); cards.Add(p.Id,new Card(p)); };
            monitor.Input += (p,s) => cards[p.Id].Update(s);
            monitor.Disconnected += p => cards.Remove(p.Id);
            var xbox = Attach(0x045e,0x02ea);
            var ps = Attach(0x054c,0x0ce6);
            monitor.Tick(true);
            Check(cards.ContainsKey(xbox) && cards.ContainsKey(ps),"Missing virtual device");
            SDL_SetJoystickVirtualButton(SDL_GetJoystickFromID(xbox),0,1);
            SDL_SetJoystickVirtualButton(SDL_GetJoystickFromID(ps),1,1);
            SDL_SetJoystickVirtualAxis(SDL_GetJoystickFromID(ps),0,24000);
            SDL_SetJoystickVirtualAxis(SDL_GetJoystickFromID(xbox),5,32767);
            monitor.Tick(true);
            Check(cards[xbox].Current.Down(0) && cards[xbox].Current.RT == 100,"Xbox state");
            Check(cards[ps].Current.Down(1) && cards[ps].Current.LX > 0,"PS state");
            CheckDesktop(devices[xbox]);
            window.Empty.Visibility = Visibility.Collapsed;
            window.Scroller.Visibility = Visibility.Visible;
            window.CountLabel.Text = "1";
            window.Cards.Children.Add(cards[ps]);
            cards[ps].Edit();
            Check(window.EditorHost.Content is BindingEditor,"Change Keybinds didn't replace the dashboard");
            ((BindingEditor)window.EditorHost.Content).Close();
            var panel = cards[ps].Vibration;
            void TogglePanel() => cards[ps].TestButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            TogglePanel();
            Check(panel.Visibility == Visibility.Visible, "Panel failed to open");
            var logo = window.TitleLogo.Source;
            foreach (bool dark in new[] {false,true})
            {
                window.DarkTheme.IsChecked = dark;
                window.DarkTheme.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Layout(root,(int)window.Width,(int)window.Height);
                Check(Theme.Dark == dark && window.TitleLogo.Source != null && window.TitleLogo.Source != logo,"Theme and logo");
                logo = window.TitleLogo.Source;
                Check(window.Scroller.ViewportHeight > 0 && window.Scroller.ScrollableHeight == 0 && panel.ActualHeight > 0,
                    $"Vibration panel overflows by {window.Scroller.ScrollableHeight}");
            }
            window.Cards.Children.Add(cards[xbox]);
            window.CountLabel.Text = "2";
            panel.Switch.IsChecked = true;
            Check(motors == (32768,32768), $"Default intensity failed: {motors}");
            panel.Intensity.Value = 80;
            ((System.Windows.Controls.RadioButton)panel.Patterns.Children[4]).IsChecked = true;
            monitor.Tick();
            Check(motors == (52428,0), $"Alternating intensity failed: {motors}");
            Check(VibrationPanel.Levels(4,600,80) == (0,52428), "Motor swap failed");
            Check(VibrationPanel.Levels(1,450,100) == (0,0), "Pulse failed");
            Check(VibrationPanel.Levels(2,270,100) == (42598,42598), "Heartbeat failed");
            Check(VibrationPanel.Levels(3,1000,100) == (0,0), "Wave failed");
            Layout(root,1080,1320);
            TogglePanel();
            Check(motors == (0,0), "Closing panel did not stop motors");
            cards[xbox].Vibration.Switch.IsChecked = true;
            Check(cards[xbox].Vibration.Switch.IsChecked == false, "Unsupported device did not switch off");
            Layout(root,1080,1170);
            SDL_SetJoystickVirtualButton(SDL_GetJoystickFromID(xbox),0,0);
            SDL_DetachVirtualJoystick(ps);
            monitor.Tick(true);
            Check(!cards.ContainsKey(ps) && !cards[xbox].Current.Down(0),"Release or disconnect failed");
            SDL_DetachVirtualJoystick(xbox);
            monitor.Tick(true);
            Check(!cards.ContainsKey(xbox),"Final disconnect failed");
            File.WriteAllText("test.log","Passed");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText("test.log",ex.ToString());
            return 1;
        }
    }

    [DllImport("shell32.dll")] static extern bool IsUserAnAdmin();
}
