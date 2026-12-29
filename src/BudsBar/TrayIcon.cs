using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BudsBar.Protocol;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace BudsBar;

/// <summary>The taskbar icon: a pair of earbuds, or their battery level, plus a menu on right click.</summary>
public sealed class TrayIcon : IDisposable
{
    private const int LowBattery = 15;
    private const int MediumBattery = 35;

    // One earbud on a 64 by 64 grid; the other is its mirror image.
    private const double Grid = 64;
    private static readonly Geometry Earbud = Geometry.Parse(
        "M22,11 C13,9 5,15 5,24 C5,31 10,35 15,35 L15,23 C15,19 18,16 24,16 L27,16 C26,13 25,12 22,11 Z M19,24 C19,18 29,18 29,24 L29,49 C29,56 19,56 19,49 Z");

    private readonly PanelViewModel _model;
    private readonly Forms.NotifyIcon _icon = new();
    private readonly ContextMenu _menu = new();
    private readonly Window _menuOwner;
    private string? _drawn;

    public TrayIcon(PanelViewModel model, Action<System.Drawing.Point> toggle)
    {
        _model = model;
        // Menus only close on an outside click while a window of this app is in the foreground.
        _menuOwner = new Window
        {
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, AllowsTransparency = true, Background = Brushes.Transparent,
            Width = 1, Height = 1, Left = -100, Top = -100, Title = "BudsBar",
        };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
                toggle(Forms.Control.MousePosition);
            else if (e.Button == Forms.MouseButtons.Right)
                OpenMenu();
        };
        _menu.Closed += (_, _) => _menuOwner.Hide();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        Update();
        _icon.Visible = true;
    }

    public void Update()
    {
        var text = !_model.IsReady
            ? $"{_model.DeviceName}\n{_model.StatusText}"
            : $"{_model.DeviceName}\nE {_model.BatteryLeft}  D {_model.BatteryRight}\n{_model.ModeName}";
        // Windows limits the tooltip to 127 characters.
        _icon.Text = text.Length > 127 ? text[..127] : text;

        // Zero means that the earbuds have not said yet.
        var battery = _model.IsReady && _model.LowestBattery is > 0 and var level ? level : (int?)null;
        var number = _model.ShowBatteryInTray ? battery : null;
        var color = ColorFor(battery, IsTaskbarLight);
        var size = Forms.SystemInformation.SmallIconSize.Width;
        var key = $"{number} {color} {_model.IsReady} {size}";
        if (key == _drawn)
            return;
        _drawn = key;

        var old = _icon.Icon;
        _icon.Icon = Render(size, number, color, _model.IsReady);
        old?.Dispose();
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _icon.Visible = false;
        _icon.Dispose();
    }

    private static bool IsTaskbarLight =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;

    /// <summary>White or black to match the taskbar, then yellow and red as the battery runs out.</summary>
    private static Color ColorFor(int? battery, bool isTaskbarLight) => battery switch
    {
        <= LowBattery => isTaskbarLight ? Color.FromRgb(0xCF, 0x24, 0x32) : Color.FromRgb(0xFF, 0x6B, 0x6B),
        <= MediumBattery => isTaskbarLight ? Color.FromRgb(0xAB, 0x79, 0x00) : Color.FromRgb(0xFF, 0xD1, 0x47),
        _ => isTaskbarLight ? Colors.Black : Colors.White,
    };

    private void OnPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e) => _menuOwner.Dispatcher.BeginInvoke(Update);

    private void OpenMenu()
    {
        _menu.Items.Clear();
        foreach (var mode in new[] { NoiseMode.Off, NoiseMode.Ambient, NoiseMode.Adaptive, NoiseMode.Anc })
        {
            var item = new MenuItem { Header = PanelViewModel.NameOf(mode), IsEnabled = _model.IsReady, IsChecked = _model.IsReady && _model.Mode == mode };
            item.Click += (_, _) => _model.SetMode(mode);
            _menu.Items.Add(item);
        }
        _menu.Items.Add(new Separator());
        var power = new MenuItem { Header = _model.PowerHint, IsEnabled = _model.CanPower };
        power.Click += (_, _) => _model.TogglePower();
        _menu.Items.Add(power);
        var quit = new MenuItem { Header = "Sair" };
        quit.Click += (_, _) => Application.Current.Shutdown();
        _menu.Items.Add(quit);

        _menuOwner.Show();
        _menuOwner.Activate();
        _menu.PlacementTarget = _menuOwner;
        _menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        _menu.IsOpen = true;
    }

    private static System.Drawing.Icon Render(int size, int? number, Color color, bool isActive)
    {
        var brush = new SolidColorBrush(color);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushOpacity(isActive ? 1 : 0.45);
            if (number is { } value)
            {
                // "100" does not fit next to the other two-digit values at the same size.
                var text = new FormattedText(value.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.SemiBold, value > 99 ? FontStretches.Condensed : FontStretches.Normal),
                    size * (value > 99 ? 0.68 : 0.86), brush, 1);
                dc.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
            }
            else
            {
                dc.PushTransform(new ScaleTransform(size / Grid, size / Grid));
                dc.DrawGeometry(brush, null, Earbud);
                dc.PushTransform(new ScaleTransform(-1, 1, Grid / 2, 0));
                dc.DrawGeometry(brush, null, Earbud);
            }
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return ToIcon(bitmap, size);
    }

    /// <summary>Wraps the picture as a single-image .ico, which Windows accepts with PNG content.</summary>
    private static System.Drawing.Icon ToIcon(BitmapSource bitmap, int size)
    {
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var png = new MemoryStream();
        encoder.Save(png);

        using var ico = new MemoryStream();
        using var writer = new BinaryWriter(ico);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((byte)size);
        writer.Write((byte)size);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write((uint)png.Length);
        writer.Write(22u);
        writer.Write(png.ToArray());
        ico.Position = 0;
        return new System.Drawing.Icon(ico, size, size);
    }
}
