using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Contrax;

public partial class MainWindow : Window
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [STAThread]
    static int Main(string[] args)
    {
        var app = new Application();
        bool testing = args.Contains("--test");
        Theme.Initialize(testing);
        if (testing) return SmokeTest.Run();
        return app.Run(new MainWindow());
    }

    readonly Dictionary<uint, Card> cards = [];
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    Monitor? monitor;

    public MainWindow() : this(false) { }
    internal MainWindow(bool testing)
    {
        InitializeComponent();
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            AdminButton.Visibility = Visibility.Collapsed;
        DarkTheme.IsChecked = Theme.Dark;
        DarkTheme.Click += (_,_) =>
        {
            Theme.Apply(DarkTheme.IsChecked == true,save: !testing);
            UpdateChrome();
        };
        SourceInitialized += (_,_) => UpdateChrome();
        timer.Tick += (_, _) => Poll(false);
        if (!testing) Loaded += (_, _) => Poll(true);
        StateChanged += (_,_) =>
        {
            bool maximized = WindowState == WindowState.Maximized;
            FrameRoot.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            SizeButton.ToolTip = maximized ? "Restore" : "Maximize";
            SizeIcon.Data = Geometry.Parse(maximized ? "M0 3H10V13H0Z M3 3V0H13V10H10" : "M0 0H12V12H0Z");
        };
        Deactivated += (_,_) => (EditorHost.Content as BindingEditor)?.EndCapture();
        PreviewKeyDown += (_,e) =>
        {
            if (GuideOverlay.IsVisible && e.Key == System.Windows.Input.Key.Escape)
            {
                Guide(this,e);
                e.Handled = true;
            }
        };
        Closed += (_, _) => { timer.Stop(); ReleaseCards(); monitor?.Dispose(); };
    }

    void UpdateChrome()
    {
        int dark = Theme.Dark ? 1 : 0;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0) DwmSetWindowAttribute(handle,20,ref dark,4);
    }

    void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void ResizeWindow(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Exit(object sender, RoutedEventArgs e) => Close();

    internal static ProcessStartInfo AdminStartInfo()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate Contrax.");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = AppContext.BaseDirectory
        };
        if (Path.GetFileName(executable).Equals("dotnet.exe",StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(MainWindow).Assembly.Location);
        return start;
    }

    void RunAsAdmin(object sender, RoutedEventArgs e)
    {
        if (AdminButton.Visibility != Visibility.Visible) return;
        if (EditorHost.Content != null && MessageBox.Show(this,
            "Restarting will discard unsaved keybind changes. Continue?", "Run as admin",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK)
            return;
        try
        {
            using var elevated = Process.Start(AdminStartInfo());
            if (elevated == null) throw new InvalidOperationException("Windows did not start a new process.");
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            return; // UAC was cancelled.
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"Could not restart Contrax as administrator.\n\n{error.Message}",
                "Run as admin", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        Close();
    }

    internal void ShowEditor(BindingEditor editor)
    {
        Dashboard.Visibility = Visibility.Collapsed;
        EditorHost.Content = editor;
        EditorHost.Visibility = Visibility.Visible;
        editor.Finished += _ =>
        {
            EditorHost.Content = null;
            EditorHost.Visibility = Visibility.Collapsed;
            Dashboard.Visibility = Visibility.Visible;
        };
        editor.Focus();
    }

    void ReleaseCards()
    {
        foreach (var card in cards.Values) card.Shutdown();
        cards.Clear();
        Cards.Children.Clear();
    }

    void Poll(bool refresh)
    {
        try
        {
            if (monitor == null)
            {
                monitor = new Monitor();
                monitor.Connected += p =>
                {
                    cards.Add(p.Id, new Card(p));
                    Cards.Children.Add(cards[p.Id]);
                    UpdateCount();
                };
                monitor.Disconnected += p =>
                {
                    cards[p.Id].Shutdown();
                    Cards.Children.Remove(cards[p.Id]);
                    cards.Remove(p.Id);
                    UpdateCount();
                };
                monitor.Input += (p, state) => cards[p.Id].Update(state);
            }
            monitor.Tick(refresh);
            if (!timer.IsEnabled)
            {
                UpdateCount();
                timer.Start();
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or InvalidOperationException)
        {
            timer.Stop();
            monitor?.Dispose();
            monitor = null;
            ReleaseCards();
            UpdateCount();
            Hint.Text = "Check that SDL3.dll is beside Contrax.exe, then refresh.";
            Hint.ToolTip = ex.Message;
        }
    }

    void UpdateCount()
    {
        bool empty = cards.Count == 0;
        CountLabel.Text = cards.Count.ToString();
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        Hint.Text = "Connect an Xbox or PlayStation controller via USB or Bluetooth.";
        Hint.ToolTip = null;
    }

    async void Refresh(object sender, RoutedEventArgs e)
    {
        RefreshLabel.Text = "Scanning…";
        Poll(true);
        await Task.Delay(650);
        RefreshLabel.Text = "Refresh";
    }

    void Guide(object sender, RoutedEventArgs e)
    {
        bool show = GuideOverlay.Visibility == Visibility.Collapsed;
        GuideOverlay.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Dashboard.IsEnabled = EditorHost.IsEnabled = !show;
        if (EditorHost.Content is BindingEditor editor)
        {
            editor.EndCapture();
            if (!show) editor.Focus();
        }
        GuideText.Text =
        "USB\nConnect with a USB data cable and turn on the controller.\n\n" +
        "Bluetooth\nOpen Windows Settings → Bluetooth & devices → Add device.\n\n" +
        "Xbox: Turn it on and hold Pair until the Xbox light flashes rapidly.\n\n" +
        "PlayStation: With the controller off, hold PS and Share (PS4) or Create (PS5) until the light flashes.\n\n" +
        "Select the controller in Windows, then return to Contrax. If it’s missing, press Refresh.";
    }
}
