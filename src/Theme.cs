using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Contrax;

internal static class Theme
{
    static readonly string FileName = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"Contrax","theme.txt");
    static readonly (string Name,string Dark,string Light)[] Palette =
    [
        ("Page","#101011","#F2F2F7"),
        ("Bar","#19191D","#FFFFFF"),
        ("Panel","#171719","#FFFFFF"),
        ("Inset","#141416","#F5F5FA"),
        ("Group","#202024","#E5E5EF"),
        ("Dialog","#242429","#FFFFFF"),
        ("Line","#34343B","#D6D5E1"),
        ("Ink","#F3F2F6","#232131"),
        ("Muted","#B6B4BF","#5A576A"),
        ("Control","#303037","#E8E8F0"),
        ("Hover","#403952","#DCD2FC"),
        ("Tint","#332D43","#EEE8FF"),
        ("Violet","#C5AEFF","#6141B7"),
        ("Primary","#B9A2FF","#6744BC"),
        ("OnPrimary","#1B142B","#FFFFFF"),
        ("Cyan","#5DE3F3","#006D80"),
        ("Orange","#FFA45D","#A14600"),
        ("Danger","#FF998B","#AE233D"),
        ("Track","#50505A","#B7B6C5"),
        ("Modifier","#414049","#D9D9E7")
    ];
    public static bool Dark { get; private set; }

    public static void Initialize(bool testing)
    {
        bool dark = true;
        try { if (!testing && File.Exists(FileName)) dark = File.ReadAllText(FileName) != "light"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Apply(dark);
    }

    public static void Apply(bool dark, bool save = false)
    {
        Dark = dark;
        var resources = Application.Current.Resources;
        foreach (var color in Palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? color.Dark : color.Light));
            brush.Freeze();
            resources[color.Name] = brush;
        }
        var file = dark ? "Contrax-title.png" : "Contrax-light.png";
        resources["TitleLogo"] = new BitmapImage(new Uri("pack://application:,,,/icon/" + file));
        if (!save) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName,dark ? "dark" : "light");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The chosen theme remains active for this session on read-only profiles.
        }
    }
}
