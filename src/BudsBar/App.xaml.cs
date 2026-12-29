using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BudsBar;

public partial class App : Application
{
    private const string InstanceName = "BudsBar.SingleInstance";

    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _showWait;
    private BudsSession? _session;
    private AppSettings _settings = new();
    private PanelViewModel? _model;
    private PanelWindow? _panel;
    private TrayIcon? _tray;
    private bool _refreshQueued;
    private DateTime _lastTakeOver;

    public App()
    {
        // The panel is small and rarely open. Drawing it with the GPU costs as much processor time,
        // because the window is see-through, and keeps the graphics driver in memory all day.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        // WPF would otherwise draw as often as the screen refreshes, which costs more on a fast one and looks the same.
        Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(60));
    }

    /// <summary>Changes the look of everything that is open, including menus.</summary>
    public static void SetTheme(PanelTheme theme) => Current.Resources.MergedDictionaries[0] =
        new ResourceDictionary { Source = new Uri($"Themes/{theme}.xaml", UriKind.Relative) };

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Starting the app again opens the panel of the one already running.
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName, out var isFirst);
        if (!isFirst)
        {
            // Only the app the user just started may take the focus. Without passing that on, the panel would open
            // unfocused and a click elsewhere would not close it.
            AllowSetForegroundWindow(AnyProcess);
            _showRequest.Set();
            Shutdown();
            return;
        }

        _settings = AppSettings.Load();
        _session = new BudsSession { CustomBands = _settings.CustomBands, DeviceAddress = _settings.DeviceAddress };
        _model = new PanelViewModel(_session, _settings);
        _panel = new PanelWindow(_model);
        _tray = new TrayIcon(_model, _panel.Toggle);
        _model.PropertyChanged += (_, _) => _tray.Update();

        _session.Changed += QueueRefresh;
        _session.Start();
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequest, (_, _) => Dispatcher.BeginInvoke(ShowPanel), null, Timeout.Infinite, false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showWait?.Unregister(null);
        _tray?.Dispose();
        _session?.Dispose();
        base.OnExit(e);
    }

    private void ShowPanel()
    {
        var area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        _panel!.ShowAt(new(area.Right, area.Bottom));
    }

    /// <summary>The earbuds often send several packets at once; one refresh covers them all.</summary>
    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, true))
            return;
        Dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            Volatile.Write(ref _refreshQueued, false);
            _model!.Refresh();
            RememberDevice();
            TakeOverIfWanted();
        });
    }

    private void RememberDevice()
    {
        if (!_model!.IsReady || _settings.DeviceAddress == _session!.DeviceAddress)
            return;
        _settings.DeviceAddress = _session.DeviceAddress;
        _settings.Save();
    }

    private void TakeOverIfWanted()
    {
        if (!_settings.AlwaysTakeOver || !_model!.IsBusy || _session!.IsReleased || !OfficialApp.IsRunning)
            return;
        // Samsung's helper restarts with its app. Do not fight over the earbuds in a tight loop.
        if (DateTime.UtcNow - _lastTakeOver < TimeSpan.FromSeconds(10))
            return;
        _lastTakeOver = DateTime.UtcNow;
        _model.TakeOver();
    }

    private const int AnyProcess = -1;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
