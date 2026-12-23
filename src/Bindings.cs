using System.IO;
using System.Text.Json;
using System.Windows.Input;

namespace Contrax;

internal enum ActionKind
{
    Pointer, Left, Right, Middle, ScrollUp, ScrollDown, Mouse4, Mouse5, Wheel,
    Press, Text, Disable, Show, Keypad
}

internal enum RepeatMode { Normal, Repeat, Toggle }

internal sealed record Assignment(ActionKind Kind, string Text = "", Key[]? Keys = null,
    RepeatMode Mode = RepeatMode.Normal)
{
    public bool CanRepeat => Kind is not (ActionKind.Pointer or ActionKind.Wheel or ActionKind.Disable or ActionKind.Show or ActionKind.Keypad);
    public bool Mouse => Kind <= ActionKind.Wheel;
    public bool Keyboard => Kind is ActionKind.Text or ActionKind.Press or ActionKind.Keypad;
    public string Name => Kind switch
    {
        ActionKind.Pointer => "Move pointer", ActionKind.Left => "LClick", ActionKind.Right => "RClick",
        ActionKind.Middle => "Middle Click", ActionKind.ScrollUp => "Scroll Up", ActionKind.ScrollDown => "Scroll Down",
        ActionKind.Mouse4 => "Mouse 4", ActionKind.Mouse5 => "Mouse 5", ActionKind.Wheel => "Scroll vertically",
        ActionKind.Press => string.Join(" + ",Keys!.Select(KeyName)), ActionKind.Text => $"Text: {Text}",
        ActionKind.Keypad => $"↑ {KeyName(Keys![0])}   ← {KeyName(Keys[1])}   ↓ {KeyName(Keys[2])}   → {KeyName(Keys[3])}",
        ActionKind.Disable => "Input Mode Off", ActionKind.Show => "Show Keyboard", _ => ""
    };
    public static string KeyName(Key key) => key switch
    {
        Key.LeftCtrl => "Ctrl", Key.LeftShift => "Shift", Key.LeftAlt => "Alt", Key.Return => "Enter",
        Key.LWin => "Win", _ => key.ToString()
    };
    public bool Valid(int index) => Enum.IsDefined(Kind) && Enum.IsDefined(Mode) &&
        (CanRepeat || Mode == RepeatMode.Normal) && Kind switch
    {
        ActionKind.Text => Text is { Length: > 0 and <= 256 },
        ActionKind.Press => Keys is { Length: > 0 and <= 10 } && Keys.All(k => Enum.IsDefined(k) && KeyInterop.VirtualKeyFromKey(k) != 0),
        ActionKind.Pointer or ActionKind.Wheel => index is 28 or 29,
        ActionKind.Keypad => index is 28 or 29 && Keys is { Length: 4 } &&
            Keys.All(k => Enum.IsDefined(k) && KeyInterop.VirtualKeyFromKey(k) != 0),
        _ => true
    };
}

internal sealed class Bindings
{
    public Dictionary<int,Assignment> Actions { get; set; } = new()
    {
        [29] = new(ActionKind.Pointer), [9] = new(ActionKind.Left), [10] = new(ActionKind.Right),
        [6] = new(ActionKind.Show), [4] = new(ActionKind.Disable)
    };
    public int? Find(ActionKind kind)
    {
        foreach (var (index,value) in Actions)
            if (value.Kind == kind) return index;
        return null;
    }
    public int Left => Find(ActionKind.Left)!.Value;
    public int Right => Find(ActionKind.Right)!.Value;
    public int Show => Find(ActionKind.Show)!.Value;
    public int? Disable => Find(ActionKind.Disable);
    public bool LeftStick => Find(ActionKind.Pointer) == 28;
    static readonly ActionKind[] required = [ActionKind.Left,ActionKind.Right,ActionKind.Show,ActionKind.Pointer];
    public bool IsRequired(int index) => Actions.TryGetValue(index,out var action) && required.Contains(action.Kind);
    public string Missing => string.Join(", ",required.Where(k => Find(k) == null).Select(k => new Assignment(k).Name));
    public void Assign(int index, Assignment? action)
    {
        if (action == null)
        {
            if (!IsRequired(index)) Actions.Remove(index);
            return;
        }
        if ((required.Contains(action.Kind) || action.Kind == ActionKind.Disable) && Find(action.Kind) is int old)
            Actions.Remove(old);
        Actions[index] = action;
    }
    public bool Valid(Pad pad) => Actions != null &&
        Actions.All(p => (p.Key is 28 or 29 || pad.Controls.Contains(p.Key)) && p.Value?.Valid(p.Key) == true) &&
        required.All(k => Actions.Values.Count(v => v.Kind == k) == 1) &&
        Actions.Values.Count(v => v.Kind == ActionKind.Disable) <= 1;

    static string FileName(Pad pad)
    {
        var name = string.Concat(pad.Name.Where(char.IsLetterOrDigit).Take(64));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Contrax", (pad.Sony ? "PS-" : "Pad-") + name + ".json");
    }

    // Import profiles saved by the previous list-based editor.
    sealed record Shortcut(string Text, Key Key);
    sealed class Legacy
    {
        public bool LeftStick { get; set; }
        public int Left { get; set; } = 9;
        public int Right { get; set; } = 10;
        public int Show { get; set; } = 6;
        public int? Disable { get; set; } = 4;
        public Dictionary<int,Shortcut> Shortcuts { get; set; } = [];
        public Bindings Import()
        {
            var map = new Bindings { Actions = [] };
            foreach (var (i,s) in Shortcuts ?? [])
                if (s != null) map.Actions[i] = s.Key == Key.None ? new(ActionKind.Text,s.Text) : new(ActionKind.Press,Keys:[s.Key]);
            map.Assign(Left, new(ActionKind.Left));
            map.Assign(Right, new(ActionKind.Right));
            map.Assign(Show, new(ActionKind.Show));
            map.Assign(LeftStick ? 28 : 29, new(ActionKind.Pointer));
            if (Disable is int off && !map.Actions.ContainsKey(off)) map.Assign(off,new(ActionKind.Disable));
            return map;
        }
    }

    static readonly JsonSerializerOptions options = new() { IgnoreReadOnlyProperties = true };
    public static Bindings Load(Pad pad) => LoadFrom(pad,FileName(pad));
    internal static Bindings LoadFrom(Pad pad, string path)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new();
            var map = root.TryGetProperty(nameof(Actions),out _) ? root.Deserialize<Bindings>() : root.Deserialize<Legacy>()?.Import();
            // Scroll buttons repeated by default before per-binding modes were added.
            if (map?.Actions != null && root.TryGetProperty(nameof(Actions),out var actions))
                foreach (var (index,action) in map.Actions.ToArray())
                    if (action?.Kind is ActionKind.ScrollUp or ActionKind.ScrollDown &&
                        actions.TryGetProperty(index.ToString(),out var saved) && !saved.TryGetProperty(nameof(Assignment.Mode),out _))
                        map.Actions[index] = action with { Mode = RepeatMode.Repeat };
            if (map?.Valid(pad) == true) return map;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }
    public void Save(Pad pad) => SaveTo(FileName(pad));
    internal void SaveTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp",JsonSerializer.Serialize(this,options));
        File.Move(path + ".tmp",path,true);
    }
}
