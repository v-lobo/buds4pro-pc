using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BudsBar;

/// <summary>The panel that opens above the tray icon.</summary>
public partial class PanelWindow : Window
{
    private const double GapToTaskbar = 4;
    private const double ArrowWidth = 22;
    private const double ArrowInset = 26;
    private const int SlideTime = 240;

    /// <summary>How much of the chosen transparency each surface takes. Tiles carry small text, so they stay more solid.</summary>
    private static readonly (string Name, double Share)[] Surfaces = [("PanelBrush", 1), ("Tile", 0.6), ("TileHover", 0.6)];

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>
    /// Color of the current noise mode. It animates here and is published as a new brush each time,
    /// because WPF freezes brushes that style triggers use.
    /// </summary>
    private static readonly DependencyProperty AccentColorProperty = DependencyProperty.Register(
        "AccentColor", typeof(Color), typeof(PanelWindow), new((d, e) => ((PanelWindow)d).PublishAccent((Color)e.NewValue)));

    private readonly PanelViewModel _model;
    private Color _accent;
    private int _transparency;
    private readonly double _fullHeight;
    private readonly DispatcherTimer _cleanUp = new() { Interval = TimeSpan.FromSeconds(3) };
    private DateTime _hiddenAt;
    private bool _isInSettings;

    public PanelWindow(PanelViewModel model)
    {
        _model = model;
        _accent = model.Accent;
        SetValue(AccentColorProperty, _accent);
        InitializeComponent();
        _fullHeight = Root.Height;
        DataContext = model;
        PublishSurfaces();
        model.PropertyChanged += OnModelChanged;
        Deactivated += (_, _) => HidePanel();
        _cleanUp.Tick += (_, _) => CleanUp();
        PreviewKeyDown += OnKey;
        MainPage.SizeChanged += (_, _) => UpdateReady();
    }

    /// <summary>Opens the panel with its arrow at a point given in screen pixels, or closes it when it is open.</summary>
    public void Toggle(System.Drawing.Point anchor)
    {
        // Clicking the tray icon takes the focus away first, which already closed the panel.
        if (IsVisible || DateTime.UtcNow - _hiddenAt < TimeSpan.FromMilliseconds(250))
            HidePanel();
        else
            ShowAt(anchor);
    }

    public void ShowAt(System.Drawing.Point anchor)
    {
        _cleanUp.Stop();
        _model.PanelOpening();
        ShowSettings(false, animate: false);
        Opacity = 0;
        Show();
        FitHeight(animate: false);
        Place(anchor);
        Activate();
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
        BeginAnimation(OpacityProperty, Animation(0, 1, 140));
        RootOffset.BeginAnimation(TranslateTransform.YProperty, Animation(14, 0, 200));
    }

    private void HidePanel()
    {
        if (!IsVisible)
            return;
        _hiddenAt = DateTime.UtcNow;
        Hide();
        _cleanUp.Start();
    }

    /// <summary>
    /// Gives back the memory that showing the panel used. The app may now sit idle for hours,
    /// and without new work the garbage collector would not run by itself.
    /// </summary>
    private void CleanUp()
    {
        _cleanUp.Stop();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    private void Place(System.Drawing.Point anchor)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var area = System.Windows.Forms.Screen.FromPoint(anchor).WorkingArea;

        // Move to the right monitor first, because its scale decides the size in pixels.
        SetWindowPos(handle, 0, area.Left, area.Top, 0, 0, NoSize | NoZOrder | NoActivate);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int width = (int)(Width * scale), height = (int)(Height * scale);
        var left = Math.Clamp(anchor.X - width / 2, area.Left, area.Right - width);
        var top = area.Bottom - height + (int)(GapToTaskbar * scale);
        SetWindowPos(handle, 0, left, top, 0, 0, NoSize | NoZOrder | NoActivate);

        var arrow = (anchor.X - left) / scale - Root.Margin.Left - ArrowWidth / 2;
        var widest = Width - Root.Margin.Left - Root.Margin.Right - ArrowInset - ArrowWidth;
        Arrow.Margin = Arrow.Margin with { Left = Math.Clamp(arrow, ArrowInset, widest) };
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_accent != _model.Accent)
        {
            _accent = _model.Accent;
            BeginAnimation(AccentColorProperty, new ColorAnimation(_accent, TimeSpan.FromMilliseconds(IsVisible ? 350 : 0)));
        }
        if (_transparency != _model.Transparency)
            PublishSurfaces();
        UpdateReady();
    }

    /// <summary>
    /// Makes only the surfaces see-through; text and icons stay solid.
    /// Each "…Surface" brush is the plain brush of that name with its share of the chosen transparency.
    /// </summary>
    private void PublishSurfaces()
    {
        _transparency = _model.Transparency;
        foreach (var (name, share) in Surfaces)
        {
            var brush = ((SolidColorBrush)FindResource(name)).Clone();
            brush.Opacity = 1 - share * _transparency / 100;
            brush.Freeze();
            Resources[name + "Surface"] = brush;
        }
    }

    private void PublishAccent(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Resources["Accent"] = brush;
    }

    private void UpdateReady() => Earbuds.Opacity = _model.IsReady ? 1 : 0.35;

    /// <summary>Gives the panel its full height, or only what is left without the details when they are hidden.</summary>
    private void FitHeight(bool animate = true)
    {
        // Without a layout there is nothing to measure yet. ShowAt calls this again once the panel is up.
        if (!IsVisible)
            return;
        UpdateLayout();
        var isCollapsed = _model.IsCollapsed;
        var height = isCollapsed && !_isInSettings ? Root.ActualHeight - DetailsRow.ActualHeight : _fullHeight;
        var duration = animate ? SlideTime : 0;

        if (!isCollapsed)
            Details.Visibility = Visibility.Visible;
        var resize = Animation(null, height, duration);
        resize.Completed += (_, _) =>
        {
            // Out of sight must also mean out of reach for the keyboard.
            if (_model.IsCollapsed)
                Details.Visibility = Visibility.Hidden;
        };
        Root.BeginAnimation(HeightProperty, resize);
        DetailsArrow.BeginAnimation(RotateTransform.AngleProperty, Animation(null, isCollapsed ? 180 : 0, duration));
    }

    private void ShowSettings(bool open, bool animate = true)
    {
        _isInSettings = open;
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var duration = animate ? SlideTime : 0;
        SettingsPage.Visibility = Visibility.Visible;
        MainPage.Visibility = Visibility.Visible;
        MainOffset.BeginAnimation(TranslateTransform.XProperty, Animation(null, open ? -width : 0, duration));
        var slide = Animation(null, open ? 0 : width, duration);
        slide.Completed += (_, _) =>
        {
            // The page that slid away must not keep keyboard focus or go on animating.
            var isOpen = SettingsOffset.X < width / 2;
            SettingsPage.Visibility = isOpen ? Visibility.Visible : Visibility.Collapsed;
            MainPage.Visibility = isOpen ? Visibility.Hidden : Visibility.Visible;
        };
        SettingsOffset.BeginAnimation(TranslateTransform.XProperty, slide);
        FitHeight(animate);
        if (open)
        {
            SettingsScroll.ScrollToTop();
            BackButton.Focus();
        }
    }

    private static DoubleAnimation Animation(double? from, double to, int milliseconds) =>
        new(to, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? milliseconds : 0)) { From = from, EasingFunction = Ease };

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        e.Handled = true;
        if (MainPage.IsVisible)
            HidePanel();
        else
            ShowSettings(false);
    }

    private void OnPower(object sender, RoutedEventArgs e) => _model.TogglePower();
    private void OnLevelDown(object sender, RoutedEventArgs e) => _model.Level--;
    private void OnLevelUp(object sender, RoutedEventArgs e) => _model.Level++;
    private void OnToggleDetails(object sender, RoutedEventArgs e)
    {
        _model.IsCollapsed = !_model.IsCollapsed;
        FitHeight();
    }

    private void OnTakeOver(object sender, RoutedEventArgs e) => _model.TakeOver();
    private void OnFind(object sender, RoutedEventArgs e) => _model.ToggleFind();
    private void OnOpenSettings(object sender, RoutedEventArgs e) => ShowSettings(true);
    private void OnCloseSettings(object sender, RoutedEventArgs e) => ShowSettings(false);
    private void OnOpenOfficialApp(object sender, RoutedEventArgs e) => _model.OpenOfficialApp();
    private void OnQuit(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    private const uint NoSize = 0x1, NoZOrder = 0x4, NoActivate = 0x10;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
