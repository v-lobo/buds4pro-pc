using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using BudsBar.Controls;

namespace BudsBar;

/// <summary>The panel that opens above the tray icon.</summary>
public partial class PanelWindow : Window
{
    private const double GapToTaskbar = 4;
    private const double ArrowWidth = 22;
    private const double ArrowInset = 26;
    private const int SlideTime = 240;

    // The glass theme moves on springs, which need longer to settle.
    private const int SpringTime = 420;
    private const int CloseTime = 120;

    /// <summary>How far the main page steps aside when the settings slide over the glass.</summary>
    private const double Parallax = 130;

    /// <summary>How much of the chosen transparency each surface of the solid theme takes. Tiles carry small text, so they stay more solid.</summary>
    private static readonly (string Name, double Share)[] Surfaces = [("PanelBrush", 1), ("Tile", 0.6), ("TileHover", 0.6)];

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Settle = new SpringEase { Damping = 0.86 };
    private static readonly IEasingFunction Bounce = new SpringEase { Damping = 0.74 };

    private readonly PanelViewModel _model;

    /// <summary>The way from the color of the last noise mode to that of the current one, from 0 to 1.</summary>
    private readonly Spring _tint;

    private Color _lastAccent, _shownAccent, _accent;
    private bool _skipTint;
    private bool _isGlass;
    private int _transparency = -1;
    private readonly double _fullHeight;
    private readonly DispatcherTimer _cleanUp = new() { Interval = TimeSpan.FromSeconds(3) };
    private DateTime _hiddenAt;
    private bool _isInSettings;
    private bool _isClosing;

    public PanelWindow(PanelViewModel model)
    {
        _model = model;
        _lastAccent = _accent = model.Accent;
        _tint = new Spring(1, PublishAccent) { Response = 0.3, Damping = 1 };
        PublishAccent();
        InitializeComponent();
        _fullHeight = Root.Height;
        DataContext = model;
        UpdateLook();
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
        _isClosing = false;
        IsHitTestVisible = true;
        _model.PanelOpening();
        ShowSettings(false, animate: false);
        Opacity = 0;
        Show();
        FitHeight(animate: false);
        Place(anchor);
        // The sound waves are drawn anew many times a second. The earbuds in front of them never change.
        Earbuds.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (_isGlass)
            TakePicture();
        Activate();
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
        BeginAnimation(OpacityProperty, Animation(0, 1, 140, Ease));
        if (_isGlass)
            Resize(0.8, 1, SpringTime, Bounce);
        else
            RootOffset.BeginAnimation(TranslateTransform.YProperty, Animation(14, 0, 200, Ease));
    }

    private void HidePanel()
    {
        if (!IsVisible || _isClosing)
            return;
        _hiddenAt = DateTime.UtcNow;
        _isClosing = true;
        if (!_isGlass)
        {
            Vanish();
            return;
        }
        IsHitTestVisible = false;
        Resize(null, 0.9, CloseTime, Ease);
        var fade = Animation(null, 0, CloseTime, Ease);
        fade.Completed += (_, _) =>
        {
            // It may have been opened again in the meantime.
            if (_isClosing)
                Vanish();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    private void Vanish()
    {
        Hide();
        _isClosing = false;
        _cleanUp.Start();
    }

    /// <summary>Lets the panel grow out of the tray icon, or shrink back into it.</summary>
    private void Resize(double? from, double to, int milliseconds, IEasingFunction ease)
    {
        Root.RenderTransformOrigin = new(ArrowTip / Root.ActualWidth, 1);
        // This way only one bitmap is scaled for each frame, instead of every text and shape in the panel.
        Root.CacheMode = new BitmapCache(VisualTreeHelper.GetDpi(this).DpiScaleX);
        var size = Animation(from, to, milliseconds, ease);
        size.Completed += (_, _) => Root.CacheMode = null;
        RootSize.BeginAnimation(ScaleTransform.ScaleXProperty, size);
        RootSize.BeginAnimation(ScaleTransform.ScaleYProperty, size);
    }

    /// <summary>
    /// Gives back the memory that showing the panel used. The app may now sit idle for hours,
    /// and without new work the garbage collector would not run by itself.
    /// </summary>
    private void CleanUp()
    {
        _cleanUp.Stop();
        Glass.Release();
        Earbuds.CacheMode = null;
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
            (_lastAccent, _accent) = (_shownAccent, _model.Accent);
            _tint.Jump(IsVisible ? 0 : 1);
            _tint.Go(1);
        }
        UpdateLook();
        UpdateReady();
    }

    /// <summary>Brings the theme and the transparency up to date, if they changed.</summary>
    private void UpdateLook()
    {
        if (_isGlass != _model.IsGlass)
        {
            _isGlass = _model.IsGlass;
            App.SetTheme(_isGlass ? PanelTheme.Glass : PanelTheme.Solid);
            SolidBack.Visibility = _isGlass ? Visibility.Collapsed : Visibility.Visible;
            if (_isGlass && IsVisible)
                TakePicture();
            else
                Glass.Release();
        }
        else if (_transparency == _model.Transparency)
        {
            return;
        }
        PublishSurfaces();
    }

    /// <summary>
    /// Makes only the surfaces see-through; text and icons stay solid.
    /// Each "…Surface" brush is the plain brush of that name with its share of the chosen transparency.
    /// The glass takes the transparency itself, and its tiles are already see-through.
    /// </summary>
    private void PublishSurfaces()
    {
        _transparency = _model.Transparency;
        foreach (var (name, share) in Surfaces)
        {
            var brush = ((SolidColorBrush)FindResource(name)).Clone();
            brush.Opacity = _isGlass ? 1 : 1 - share * _transparency / 100;
            brush.Freeze();
            Resources[name + "Surface"] = brush;
        }
        if (_isGlass)
            Glass.Clarity = _transparency / PanelViewModel.MaxTransparency;
        PublishArrow();
    }

    private void PublishArrow() => Resources["ArrowFill"] = _isGlass ? Glass.BottomBrush(ArrowTip) : Resources["PanelBrushSurface"];

    /// <summary>Takes a picture of what is behind the panel, at its full height even while it is collapsed.</summary>
    private void TakePicture()
    {
        var handle = new WindowInteropHelper(this).Handle;
        GetWindowRect(handle, out var window);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int width = Pixels(Width - Root.Margin.Left - Root.Margin.Right), height = Pixels(_fullHeight - Glass.Margin.Bottom);
        Glass.Take(handle, new(window.Left + Pixels(Root.Margin.Left), window.Bottom - Pixels(Glass.Margin.Bottom) - height, width, height), scale);
        PublishArrow();

        int Pixels(double length) => (int)Math.Round(length * scale, MidpointRounding.AwayFromZero);
    }

    /// <summary>Horizontal position of the arrow inside the panel.</summary>
    private double ArrowTip => Arrow.Margin.Left + ArrowWidth / 2;

    /// <summary>
    /// Publishes the color as a new brush each time, because WPF freezes brushes that style triggers use.
    /// Everything that uses it has to look it up again, so on the way every other step will do.
    /// </summary>
    private void PublishAccent()
    {
        _skipTint = !_skipTint && _tint.Value != _tint.Target;
        var share = (float)Math.Clamp(_tint.Value, 0, 1);
        var color = Color.Add(Color.Multiply(_lastAccent, 1 - share), Color.Multiply(_accent, share));
        color.A = 255;
        if (_skipTint || (color == _shownAccent && Resources.Contains("Accent")))
            return;
        _shownAccent = color;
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
        if (!isCollapsed)
            Details.Visibility = Visibility.Visible;
        var resize = Slide(height, animate);
        resize.Completed += (_, _) =>
        {
            // Out of sight must also mean out of reach for the keyboard.
            if (_model.IsCollapsed)
                Details.Visibility = Visibility.Hidden;
        };
        Root.BeginAnimation(HeightProperty, resize);
        DetailsArrow.BeginAnimation(RotateTransform.AngleProperty, Slide(isCollapsed ? 180 : 0, animate));
        Fade(Details, isCollapsed ? 0 : 1, animate);
    }

    private void ShowSettings(bool open, bool animate = true)
    {
        _isInSettings = open;
        var width = ActualWidth > 0 ? ActualWidth : Width;
        SettingsPage.Visibility = Visibility.Visible;
        MainPage.Visibility = Visibility.Visible;
        MainOffset.BeginAnimation(TranslateTransform.XProperty, Slide(!open ? 0 : _isGlass ? -Parallax : -width, animate));
        Fade(MainPage, open ? 0 : 1, animate);
        Fade(SettingsPage, open ? 1 : 0, animate);
        var slide = Slide(open ? 0 : width, animate);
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

    /// <summary>Moves something inside the panel from where it is now, in the manner of the theme.</summary>
    private DoubleAnimation Slide(double to, bool animate) =>
        _isGlass ? Animation(null, to, animate ? SpringTime : 0, Settle) : Animation(null, to, animate ? SlideTime : 0, Ease);

    /// <summary>Things on glass have no background that could cover what they slide over, so they fade as well.</summary>
    private void Fade(UIElement element, double to, bool animate) =>
        element.BeginAnimation(OpacityProperty, _isGlass ? Animation(null, to, animate ? SlideTime / 2 : 0, Ease) : null);

    private static DoubleAnimation Animation(double? from, double to, int milliseconds, IEasingFunction ease) =>
        new(to, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? milliseconds : 0)) { From = from, EasingFunction = ease };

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

    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Bounds bounds);
}
