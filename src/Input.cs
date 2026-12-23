using System.Runtime.InteropServices;

namespace Contrax;

internal static class Sdl
{
    const string Lib = "SDL3.dll";
    [DllImport(Lib)] internal static extern byte SDL_Init(uint flags);
    [DllImport(Lib)] internal static extern void SDL_Quit();
    [DllImport(Lib)] internal static extern nint SDL_GetError();
    [DllImport(Lib)] internal static extern byte SDL_SetHint(string key, string value);
    [DllImport(Lib)] internal static extern void SDL_PumpEvents();
    [DllImport(Lib)] internal static extern void SDL_FlushEvents(uint first, uint last);
    [DllImport(Lib)] internal static extern nint SDL_GetGamepads(out int count);
    [DllImport(Lib)] internal static extern void SDL_free(nint memory);
    [DllImport(Lib)] internal static extern nint SDL_OpenGamepad(uint id);
    [DllImport(Lib)] internal static extern void SDL_CloseGamepad(nint pad);
    [DllImport(Lib)] internal static extern nint SDL_GetGamepadName(nint pad);
    [DllImport(Lib)] internal static extern int SDL_GetGamepadType(nint pad);
    [DllImport(Lib)] internal static extern ushort SDL_GetGamepadVendor(nint pad);
    [DllImport(Lib)] internal static extern byte SDL_GetGamepadButton(nint pad, int index);
    [DllImport(Lib)] internal static extern byte SDL_GamepadHasButton(nint pad, int index);
    [DllImport(Lib)] internal static extern short SDL_GetGamepadAxis(nint pad, int index);
    [DllImport(Lib)] internal static extern byte SDL_RumbleGamepad(nint pad, ushort low, ushort high, uint durationMs);
    internal static Exception Error() => new InvalidOperationException(Marshal.PtrToStringUTF8(SDL_GetError()));
}

internal readonly record struct Sample(uint Buttons, int LX, int LY, int RX, int RY, int LT, int RT)
{
    public bool Down(int index) => index switch
    {
        26 => LT >= 35, 27 => RT >= 35,
        28 => Math.Max(Math.Abs(LX),Math.Abs(LY)) >= 50,
        29 => Math.Max(Math.Abs(RX),Math.Abs(RY)) >= 50,
        _ => (Buttons & (1u << index)) != 0
    };
}

internal sealed class Pad(uint id, nint handle)
{
    public uint Id => id;
    public string Name { get; } = Marshal.PtrToStringUTF8(Sdl.SDL_GetGamepadName(handle)) ?? "Gamepad";
    public bool Sony { get; } = Sdl.SDL_GetGamepadType(handle) is 4 or 5 or 6 ||
                               Sdl.SDL_GetGamepadVendor(handle) == 0x054c;
    public string[] Keys => Sony ? PlayStation : Xbox;
    public string Label(int i) => i switch
    {
        26 => Sony ? "L2" : "LT", 27 => Sony ? "R2" : "RT",
        28 => "Left stick · Move", 29 => "Right stick · Move",
        7 => "Left stick · Click", 8 => "Right stick · Click",
        >= 11 and <= 14 => "D-pad " + Keys[i],
        _ => Keys[i]
    };
    public int[] Controls { get; } = Enumerable.Range(0,28)
        .Where(i => i < 15 || i >= 26 || Sdl.SDL_GamepadHasButton(handle,i) != 0).ToArray();
    static readonly string[] Xbox = ["A","B","X","Y","View","Xbox","Menu","LS","RS","LB","RB",
        "Up","Down","Left","Right","Share","R1","L1","R2","L2","Touchpad","M2","M3","M4","M5","M6"];
    static readonly string[] PlayStation = ["Cross","Circle","Square","Triangle","Share","PS","Options","L3","R3","L1","R1",
        "Up","Down","Left","Right","Mic","R4","L4","R5","L5","Touchpad","M2","M3","M4","M5","M6"];

    public Sample Read()
    {
        int Axis(int i)
        {
            double value = Sdl.SDL_GetGamepadAxis(handle, i) / 32768.0;
            if (i < 4 && Math.Abs(value) < .10) return 0;
            return (int)Math.Round(value * 100);
        }
        uint buttons = 0;
        for (int i = 0; i < Keys.Length; i++)
            if (Sdl.SDL_GetGamepadButton(handle, i) != 0) buttons |= 1u << i;
        return new(buttons, Axis(0), Axis(1), Axis(2), Axis(3), Axis(4), Axis(5));
    }

    bool vibrating;
    public bool Rumble(ushort low, ushort high)
    {
        bool on = low != 0 || high != 0;
        // Renew short commands so a stalled UI cannot leave the motors running.
        bool ok = Sdl.SDL_RumbleGamepad(handle, low, high, on ? 250u : 0u) != 0;
        vibrating = ok && on;
        return ok;
    }

    public void Close()
    {
        if (vibrating) Rumble(0, 0);
        Sdl.SDL_CloseGamepad(handle);
    }
}

internal sealed class Monitor : IDisposable
{
    readonly Dictionary<uint, Pad> devices = [];
    long nextScan;
    public event Action<Pad>? Connected;
    public event Action<Pad>? Disconnected;
    public event Action<Pad, Sample>? Input;

    public Monitor()
    {
        Sdl.SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
        const uint gamepad = 0x2000;
        if (Sdl.SDL_Init(gamepad) == 0) throw Sdl.Error();
    }

    public void Tick(bool refresh = false)
    {
        Sdl.SDL_PumpEvents();
        Sdl.SDL_FlushEvents(0, 0xffff);
        if (refresh || Environment.TickCount64 >= nextScan)
        {
            nextScan = Environment.TickCount64 + 500;
            Scan();
        }
        foreach (var pad in devices.Values) Input?.Invoke(pad, pad.Read());
    }

    void Scan()
    {
        nint list = Sdl.SDL_GetGamepads(out int count);
        if (list == 0) throw Sdl.Error();
        HashSet<uint> ids = [];
        try
        {
            for (int i = 0; i < count; i++) ids.Add((uint)Marshal.ReadInt32(list, 4 * i));
        }
        finally { Sdl.SDL_free(list); }
        foreach (uint id in devices.Keys.Except(ids).ToArray())
        {
            var pad = devices[id];
            devices.Remove(id);
            pad.Close();
            Disconnected?.Invoke(pad);
        }
        foreach (uint id in ids)
        {
            if (devices.ContainsKey(id)) continue;
            var handle = Sdl.SDL_OpenGamepad(id);
            if (handle == 0) continue; // Retry unavailable devices on the next scan.
            var pad = new Pad(id, handle);
            devices.Add(id, pad);
            Connected?.Invoke(pad);
        }
    }

    public void Dispose()
    {
        foreach (var pad in devices.Values) pad.Close();
        devices.Clear();
        Sdl.SDL_Quit();
    }
}
