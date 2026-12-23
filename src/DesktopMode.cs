using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace Contrax;

internal interface IOutput
{
    bool Move(int x, int y);
    bool Mouse(int button, bool down);
    bool Scroll(int steps);
    bool Combo(Key[] keys);
    bool Text(string value);
    bool Tap(Key key);
    bool Hold(Key key, bool down);
    bool Clear();
}

internal sealed class WindowsOutput : IOutput
{
    // Win32 INPUT on x64: the mouse and keyboard payloads share a union.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(16)] public int MouseData;
        [FieldOffset(20)] public uint MouseFlags;
        [FieldOffset(8)] public ushort VirtualKey;
        [FieldOffset(10)] public ushort Character;
        [FieldOffset(12)] public uint KeyFlags;
    }

    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] events, int size);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint pid);

    static bool Send(params Input[] events) => SendInput((uint)events.Length, events, 40) == events.Length;
    static bool ExternalTarget()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        return pid != 0 && pid != Environment.ProcessId;
    }

    public bool Move(int x, int y) => Send(new Input { MouseFlags = 1, X = x, Y = y });
    public bool Mouse(int button, bool down) => Send(button <= 3
        ? new Input { MouseFlags = (down ? 2u : 4u) << (2 * (button - 1)) }
        : new Input { MouseFlags = down ? 0x80u : 0x100u, MouseData = button - 3 });
    public bool Scroll(int steps) => Send(new Input { MouseFlags = 0x800, MouseData = steps * 120 });
    public bool Combo(Key[] keys) => ExternalTarget() && Send(
        [..keys.Select(k => Stroke(k)), ..keys.Reverse().Select(k => Stroke(k,true))]);

    public bool Text(string value)
    {
        if (!ExternalTarget()) return false;
        var events = new Input[value.Length * 2];
        for (int i = 0; i < value.Length; i++)
        {
            events[i*2] = new() { Type = 1, Character = value[i], KeyFlags = 4 };
            events[i*2+1] = new() { Type = 1, Character = value[i], KeyFlags = 6 };
        }
        return Send(events);
    }

    static Input Stroke(Key key, bool up = false) => new()
    {
        Type = 1, VirtualKey = (ushort)KeyInterop.VirtualKeyFromKey(key),
        KeyFlags = (up ? 2u : 0u) | (key is >= Key.PageUp and <= Key.Down or Key.Delete or Key.Insert
            or Key.RightAlt or Key.RightCtrl or Key.LWin or Key.RWin or Key.Divide ? 1u : 0u)
    };
    public bool Tap(Key key) => ExternalTarget() && Send(Stroke(key), Stroke(key,true));
    public bool Hold(Key key, bool down) => (!down || ExternalTarget()) && Send(Stroke(key,!down));
    public bool Clear() => ExternalTarget() && Send(Stroke(Key.LeftCtrl), Stroke(Key.A), Stroke(Key.A,true),
        Stroke(Key.LeftCtrl,true), Stroke(Key.Back), Stroke(Key.Back,true));
}

internal sealed class DesktopMode
{
    static DesktopMode? active;
    readonly IOutput output;
    readonly Pad pad;
    public Bindings Map { get; set; }
    public bool Enabled { get; private set; }
    public KeyboardWindow? Keyboard { get; private set; }
    internal Window? Prompt { get; private set; }
    public string? Error { get; private set; }
    public event Action? Changed;
    Sample previous;
    int pending, held;
    bool chord;
    long pressedAt, lastFrame;
    double fx, fy;
    int extraHeld;
    readonly long[] nextPulse = new long[30];
    readonly HashSet<Key> heldKeys = [];
    int directionMask;

    public DesktopMode(Pad device, IOutput? sink = null)
    {
        pad = device;
        output = sink ?? new WindowsOutput();
        Map = Bindings.Load(pad);
    }

    void Claim()
    {
        if (active != this) active?.SetEnabled(false);
        active = this;
    }

    public void SetEnabled(bool enable)
    {
        if (enable) Claim();
        Enabled = enable;
        Error = null;
        if (!enable)
        {
            Prompt?.Close();
            Release();
            Keyboard?.Close();
            if (active == this) active = null;
        }
        Changed?.Invoke();
    }

    public void ToggleKeyboard()
    {
        if (Prompt != null) return;
        if (Keyboard != null) { Keyboard.Close(); return; }
        Claim();
        Release();
        Keyboard = new KeyboardWindow(pad, output);
        Keyboard.Closed += (_, _) =>
        {
            Keyboard = null;
            Release();
            if (!Enabled && active == this) active = null;
            Changed?.Invoke();
        };
        Keyboard.Show();
        Changed?.Invoke();
    }

    void Release()
    {
        foreach (var key in heldKeys) output.Hold(key,false);
        heldKeys.Clear();
        directionMask = 0;
        if (held is 1 or 2) output.Mouse(held,false);
        ExtraButtons(0);
        Array.Clear(nextPulse);
        held = pending = 0;
        chord = false;
        fx = fy = 0;
    }

    void UpdateKeypad(Key[] keys, int x, int y)
    {
        // Use a lower release threshold to avoid chatter near the activation point.
        ReadOnlySpan<int> travel = [-y,-x,y,x];
        int next = 0;
        for (int i = 0; i < 4; i++)
        {
            int bit = 1 << i;
            if (travel[i] >= ((directionMask & bit) == 0 ? 40 : 28)) next |= bit;
        }
        if (next == directionMask) return;
        directionMask = next;
        HashSet<Key> desired = [];
        for (int i = 0; i < 4; i++)
            if ((next & (1 << i)) != 0) desired.Add(keys[i]);
        foreach (var key in heldKeys.Except(desired).ToArray())
            if (output.Hold(key,false)) heldKeys.Remove(key);
        foreach (var key in desired)
            if (!heldKeys.Contains(key) && output.Hold(key,true)) heldKeys.Add(key);
    }

    void AskToDisable()
    {
        Release();
        var body = new StackPanel();
        var prompt = Prompt = new Window
        {
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = ControllerArt.Font,
            SizeToContent = SizeToContent.WidthAndHeight, Title = "Turn off Input Mode?",
            Content = new Border { Padding = new(28), BorderBrush = Brushes.SlateGray, BorderThickness = new(1), Child = body }
        };
        prompt.SetResourceReference(Window.BackgroundProperty,"Dialog");
        prompt.SetResourceReference(Window.ForegroundProperty,"Ink");
        prompt.Resources[typeof(Button)] = Application.Current.MainWindow.FindResource(typeof(Button));
        body.Children.Add(new TextBlock { Text = "Turn off Input Mode?", FontSize = 22,
              FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Controller mouse and keyboard input will stop.",
              FontSize = 15, Margin = new(0,8,0,22) });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        body.Children.Add(buttons);
        var cancel = new Button { Content = $"{pad.Label(1)}   Cancel", Width = 165, Margin = new(0,0,12,0) };
        cancel.SetResourceReference(Button.BackgroundProperty,"Control");
        cancel.SetResourceReference(Button.ForegroundProperty,"Ink");
        var accept = new Button { Content = $"{pad.Label(0)}   Turn off", Width = 165 };
        buttons.Children.Add(cancel);
        buttons.Children.Add(accept);
        cancel.Click += (_,_) => prompt.Close();
        accept.Click += (_,_) => SetEnabled(false);
        prompt.PreviewKeyDown += (_,e) => { if (e.Key == Key.Escape) prompt.Close(); };
        prompt.Closed += (_,_) => { Prompt = null; if (Keyboard != null) Keyboard.IsEnabled = true; };
        if (Keyboard != null) Keyboard.IsEnabled = false;
        prompt.Show();
    }

    void ExtraButtons(int desired)
    {
        for (int i = 3; i <= 5; i++)
        {
            int bit = 1 << i;
            if (((extraHeld ^ desired) & bit) != 0 && output.Mouse(i,(desired & bit) != 0))
                extraHeld ^= bit;
        }
    }

    // A nonzero deadline also marks a running toggle. Never replay a backlog
    // after a slow frame, and stop before sending anything on the second press.
    bool Due(int index, RepeatMode mode, bool down, bool pressed, long now)
    {
        if (mode == RepeatMode.Normal) return pressed;
        ref long next = ref nextPulse[index];
        if (mode == RepeatMode.Repeat && !down || mode == RepeatMode.Toggle && pressed && next != 0)
        {
            next = 0;
            return false;
        }
        if (pressed)
        {
            next = now + 340;
            return true;
        }
        if (next == 0 || now < next) return false;
        next = now + 90;
        return true;
    }

    void TapMouse(int button)
    {
        if (output.Mouse(button,true)) output.Mouse(button,false);
    }

    void Clicks(bool left, bool right, long now)
    {
        int current = (left ? 1 : 0) | (right ? 2 : 0);
        int Index(int button) => button == 1 ? Map.Left : Map.Right;
        RepeatMode Mode(int button) => Map.Actions[Index(button)].Mode;
        int start = 0;
        // Wait briefly for the other bumper before starting a drag.
        if (chord)
        {
            if (current != 3 && held == 3) held = 0;
            if (current == 0) chord = false;
            return;
        }
        if (held != 0 && Math.Abs(held) != current)
        {
            if (held > 0) output.Mouse(held,false);
            held = 0;
        }
        if (current == 3)
        {
            pending = 0;
            nextPulse[Map.Left] = nextPulse[Map.Right] = 0;
            chord = true;
            held = 3;
            return;
        }
        if (pending != 0 && pending != current)
        {
            if (Mode(pending) == RepeatMode.Normal) TapMouse(pending);
            else start = pending;
            pending = 0;
        }
        if (current != 0 && held == 0)
        {
            if (pending == 0) { pressedAt = now; pending = current; }
            if (now - pressedAt >= 85)
            {
                if (Mode(current) != RepeatMode.Normal)
                {
                    start = current;
                    held = -current; // Committed to repeating, no physical mouse button held.
                }
                else if (output.Mouse(current,true)) held = current;
                pending = 0;
            }
        }
        for (int button = 1; button <= 2; button++)
        {
            if (pending == button || Mode(button) == RepeatMode.Normal) continue;
            if (Due(Index(button),Mode(button),held == -button || start == button,start == button,now))
                TapMouse(button);
        }
    }

    static int Pixels(int axis, double elapsed, ref double fraction)
    {
        double amount = Math.Max(0, Math.Abs(axis) - 16) / 84.0;
        fraction += Math.Sign(axis) * amount * amount * elapsed * .95;
        int result = (int)fraction;
        fraction -= result;
        return result;
    }

    public void Update(Sample s) => Update(s, Environment.TickCount64);
    internal void Update(Sample s, long now)
    {
        var before = previous;
        previous = s;
        var elapsed = Math.Clamp(now - lastFrame, 1, 40);
        lastFrame = now;
        if (!Enabled && Keyboard == null) return;
        bool Pressed(int i) => s.Down(i) && !before.Down(i);
        bool Available(int i) => Keyboard == null || !KeyboardWindow.Reserved(i);
        if (Prompt != null)
        {
            if (Pressed(1)) Prompt.Close();
            else if (Pressed(0)) SetEnabled(false);
            return;
        }
        if (Enabled && Map.Disable is int off && Available(off) && Pressed(off))
        {
            AskToDisable();
            return;
        }
        if (Pressed(Map.Show) && (Keyboard == null || !KeyboardWindow.Reserved(Map.Show)))
        {
            ToggleKeyboard();
            return;
        }
        if (Enabled)
        {
            if (!Map.LeftStick || Keyboard == null)
            {
                int x = Pixels(Map.LeftStick ? s.LX : s.RX, elapsed, ref fx);
                int y = Pixels(Map.LeftStick ? s.LY : s.RY, elapsed, ref fy);
                if (x != 0 || y != 0) output.Move(x,y);
            }
            Clicks(Available(Map.Left) && s.Down(Map.Left), Available(Map.Right) && s.Down(Map.Right), now);
            int buttons = held == 3 ? 1 << 3 : 0;
            foreach (var (index, action) in Map.Actions)
            {
                if (!Available(index)) continue;
                if (action.Kind is ActionKind.Middle or ActionKind.Mouse4 or ActionKind.Mouse5)
                {
                    int mouse = action.Kind == ActionKind.Middle ? 3 : action.Kind == ActionKind.Mouse4 ? 4 : 5;
                    if (action.Mode == RepeatMode.Normal)
                    {
                        if (s.Down(index)) buttons |= 1 << mouse;
                    }
                    else if (Due(index,action.Mode,s.Down(index),Pressed(index),now) && (extraHeld & (1 << mouse)) == 0)
                        TapMouse(mouse);
                }
                if (action.Kind is ActionKind.ScrollUp or ActionKind.ScrollDown &&
                    Due(index,action.Mode,s.Down(index),Pressed(index),now))
                    output.Scroll(action.Kind == ActionKind.ScrollUp ? 1 : -1);
                if (action.Kind == ActionKind.Wheel)
                {
                    int axis = index == 28 ? s.LY : s.RY;
                    bool down = Math.Abs(axis) >= 35;
                    if (Due(index,RepeatMode.Repeat,down,down && nextPulse[index] == 0,now))
                        output.Scroll(-Math.Sign(axis));
                }
            }
            ExtraButtons(buttons);
        }
        if (Keyboard != null)
        {
            Keyboard.Update(s,before,now);
            return;
        }
        foreach (var (index, binding) in Map.Actions)
        {
            if (binding.Kind == ActionKind.Keypad)
            {
                UpdateKeypad(binding.Keys!,index == 28 ? s.LX : s.RX,index == 28 ? s.LY : s.RY);
                continue;
            }
            if (!binding.Keyboard || !Due(index,binding.Mode,s.Down(index),Pressed(index),now)) continue;
            bool ok = binding.Kind == ActionKind.Text ? output.Text(binding.Text) :
                binding.Keys!.Length == 1 ? output.Tap(binding.Keys[0]) : output.Combo(binding.Keys);
            if (!ok) nextPulse[index] = 0;
            string? error = ok ? null : "Focus a text field in another app.";
            if (Error != error) { Error = error; Changed?.Invoke(); }
        }
    }
}
