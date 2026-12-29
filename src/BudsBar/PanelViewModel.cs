using System.ComponentModel;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Threading;
using BudsBar.Bluetooth;
using BudsBar.Protocol;

namespace BudsBar;

public sealed record Choice<T>(string Name, T Value);

/// <summary>One band of the custom equalizer.</summary>
public sealed class Band(string label, int gain, Action changed) : INotifyPropertyChanged
{
    private int _gain = gain;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Label => label;

    public int Gain
    {
        get => _gain;
        set
        {
            if (_gain == value)
                return;
            _gain = value;
            PropertyChanged?.Invoke(this, new(nameof(Gain)));
            changed();
        }
    }
}

/// <summary>One noise mode that pinch-and-hold may cycle through on one earbud.</summary>
public sealed record CycleOption(string Name, bool IsOn, Action Toggle)
{
    public bool IsChecked { get => IsOn; set => Toggle(); }
}

/// <summary>Turns the earbuds' state into what the panel shows, and clicks into commands.</summary>
public sealed class PanelViewModel : INotifyPropertyChanged
{
    /// <summary>Beyond this the text gets lost in whatever is behind the panel.</summary>
    public const double MaxTransparency = 70;

    private const int CenterBalance = BudsCommand.MaxBalance / 2;
    private static readonly string[] BandLabels = ["63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    /// <summary>How long Samsung's app may take to appear after being opened from here.</summary>
    private static readonly TimeSpan OfficialAppStart = TimeSpan.FromSeconds(10);

    private readonly BudsSession _session;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _bandDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private BudsState? _state;
    private bool _isFinding;
    private DateTime _handedOver;

    public PanelViewModel(BudsSession session, AppSettings settings)
    {
        _session = session;
        _settings = settings;
        Bands = [.. BandLabels.Select((label, i) => new Band(label, settings.CustomBands[i], RestartBandDelay))];
        // A dragged slider changes many times. Only the value it rests on is worth sending.
        _bandDelay.Tick += (_, _) => SendBands();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // Connection

    public LinkStatus Status { get; private set; }
    public bool IsReady => Status == LinkStatus.Connected && _state is not null;
    public bool IsBusy => Status == LinkStatus.Busy;
    public bool IsSyncing => Status == LinkStatus.Connecting || (IsReady && _session.IsSyncing);
    public string DeviceName => _session.DeviceName ?? "Galaxy Buds4 Pro";
    public string Firmware => _session.Firmware is { } version ? $"Firmware {version}" : "Firmware ainda não lido";
    public bool CanPower => Status is not LinkStatus.NotFound;
    public string PowerHint => Status is LinkStatus.Connected or LinkStatus.Busy ? "Desconectar deste PC" : "Conectar a este PC";

    public string StatusText => Status switch
    {
        LinkStatus.Connected when _session.IsSyncing => "Sincronizando…",
        LinkStatus.Connected => "Conectado",
        LinkStatus.Connecting => "Conectando…",
        LinkStatus.Busy => _session.IsReleased || OfficialApp.IsRunning ? "Em uso no app Samsung" : "Em uso em outro app",
        LinkStatus.Disconnected => "Desconectado",
        _ => "Nenhum Buds4 Pro pareado",
    };

    // Battery

    public string BatteryLeft => Percent(_state?.BatteryLeft);
    public string BatteryRight => Percent(_state?.BatteryRight);
    public string BatteryCase => Percent(_state?.BatteryCase);

    /// <summary>The earbud that runs out first.</summary>
    public int? LowestBattery => _state is { } s
        ? new[] { s.BatteryLeft, s.BatteryRight }.Where(b => b > 0).DefaultIfEmpty(0).Min()
        : null;

    // Noise

    public NoiseMode Mode => _state?.NoiseMode ?? NoiseMode.Off;
    public string ModeName => IsReady ? NameOf(Mode) : "Sem conexão";
    public bool IsOff { get => IsMode(NoiseMode.Off); set => SelectMode(value, NoiseMode.Off); }
    public bool IsAmbient { get => IsMode(NoiseMode.Ambient); set => SelectMode(value, NoiseMode.Ambient); }
    public bool IsAdaptive { get => IsMode(NoiseMode.Adaptive); set => SelectMode(value, NoiseMode.Adaptive); }
    public bool IsAnc { get => IsMode(NoiseMode.Anc); set => SelectMode(value, NoiseMode.Anc); }

    public bool HasLevel => IsReady && Mode is NoiseMode.Ambient or NoiseMode.Anc;
    public string LevelText => HasLevel ? $"{Level + 1} de {BudsCommand.MaxLevel + 1}" : "";
    public double LevelFraction => HasLevel ? (double)Level / BudsCommand.MaxLevel : 1;

    public string LevelName => !IsReady ? "" : Mode switch
    {
        NoiseMode.Ambient => "Volume do som ambiente",
        NoiseMode.Anc => "Intensidade do cancelamento",
        NoiseMode.Adaptive => "Os fones ajustam o ruído sozinhos",
        _ => "Sem controle de ruído",
    };

    /// <summary>Strength of the current mode, 0 to 4.</summary>
    public int Level
    {
        get => Mode switch
        {
            NoiseMode.Ambient => _state!.AmbientVolume,
            NoiseMode.Anc => _state!.AncLevel,
            _ => 0,
        };
        set
        {
            var level = (byte)Math.Clamp(value, 0, BudsCommand.MaxLevel);
            if (HasLevel && level != Level)
                _session.Send(Mode == NoiseMode.Ambient ? BudsCommand.SetAmbientVolume(level) : BudsCommand.SetAncLevel(level));
        }
    }

    public Color Accent => !IsReady ? Color.FromRgb(0x8A, 0x8A, 0x8E) : Mode switch
    {
        NoiseMode.Ambient => Color.FromRgb(0xD8, 0xBD, 0x92),
        NoiseMode.Anc => Color.FromRgb(0x8F, 0xB2, 0xE6),
        NoiseMode.Adaptive => Color.FromRgb(0x9A, 0xC8, 0xA8),
        _ => Color.FromRgb(0xB4, 0xB2, 0xAE),
    };

    public bool DetectConversations
    {
        get => Is(s => s.DetectConversations);
        set => _session.Send(BudsCommand.SetDetectConversations(value));
    }

    public Choice<byte>[] DetectDurations { get; } = [new("5 segundos", 0), new("10 segundos", 1), new("15 segundos", 2)];

    public byte DetectDuration
    {
        get => _state?.DetectConversationsDuration ?? 0;
        set
        {
            if (value != DetectDuration)
                _session.Send(BudsCommand.SetDetectConversationsDuration(value));
        }
    }

    public bool AncWithOneEarbud
    {
        get => Is(s => s.AncWithOneEarbud);
        set => _session.Send(BudsCommand.SetAncWithOneEarbud(value));
    }

    public bool SirenDetect
    {
        get => Is(s => s.SirenDetect);
        set => _session.Send(BudsCommand.SetSirenDetect(value));
    }

    public bool CanReduceLoudSounds => IsReady && _state!.AdaptiveResponseLevel is not null;

    public bool LoudSoundReduction
    {
        get => Is(s => s.LoudSoundReduction);
        set
        {
            if (_state?.AdaptiveResponseLevel is { } level)
                _session.Send(BudsCommand.SetLoudSoundReduction(level, value));
        }
    }

    // Sound

    public Choice<EqualizerPreset>[] Presets { get; } =
    [
        new("Normal", EqualizerPreset.Off), new("Graves", EqualizerPreset.BassBoost), new("Suave", EqualizerPreset.Soft),
        new("Dinâmico", EqualizerPreset.Dynamic), new("Nítido", EqualizerPreset.Clear), new("Agudos", EqualizerPreset.TrebleBoost),
        new("Pessoal", EqualizerPreset.Custom),
    ];

    public EqualizerPreset Equalizer
    {
        get => _state?.Equalizer ?? EqualizerPreset.Off;
        set
        {
            if (value == Equalizer)
                return;
            if (value == EqualizerPreset.Custom)
                SendBands();
            else
                _session.Send(BudsCommand.SetEqualizer(value));
        }
    }

    public bool IsCustomEqualizer => IsReady && Equalizer == EqualizerPreset.Custom;
    public Band[] Bands { get; }

    public bool AdaptiveEq
    {
        get => Is(s => s.AdaptiveEq);
        set => _session.Send(BudsCommand.SetAdaptiveEq(value));
    }

    public bool AdaptiveVolume
    {
        get => Is(s => s.AdaptiveVolume);
        set => _session.Send(BudsCommand.SetAdaptiveVolume(value));
    }

    /// <summary>-16 is left, 0 centre, 16 right.</summary>
    public int Balance
    {
        get => (_state?.StereoBalance ?? CenterBalance) - CenterBalance;
        set
        {
            if (value != Balance)
                _session.Send(BudsCommand.SetStereoBalance((byte)(value + CenterBalance)));
        }
    }

    public string BalanceText => Balance switch { 0 => "Centro", < 0 => $"Esquerda {-Balance}", _ => $"Direita {Balance}" };

    // Gestures

    public bool SinglePinch { get => Is(s => s.Gestures.SinglePinch); set => SendGestures(g => g with { SinglePinch = value }); }
    public bool DoublePinch { get => Is(s => s.Gestures.DoublePinch); set => SendGestures(g => g with { DoublePinch = value }); }
    public bool TriplePinch { get => Is(s => s.Gestures.TriplePinch); set => SendGestures(g => g with { TriplePinch = value }); }
    public bool Swipe { get => Is(s => s.Gestures.Swipe); set => SendGestures(g => g with { Swipe = value }); }
    public bool CallDoublePinch { get => Is(s => s.Gestures.CallDoublePinch); set => SendGestures(g => g with { CallDoublePinch = value }); }
    public bool CallPinchHold { get => Is(s => s.Gestures.CallPinchHold); set => SendGestures(g => g with { CallPinchHold = value }); }

    public Choice<PinchHoldAction>[] HoldActions { get; } =
        [new("Controle de ruído", PinchHoldAction.NoiseControl), new("Assistente de voz", PinchHoldAction.VoiceAssistant)];

    public PinchHoldAction HoldLeft
    {
        get => _state?.PinchHoldLeft ?? PinchHoldAction.NoiseControl;
        set
        {
            if (value != HoldLeft)
                _session.Send(BudsCommand.SetPinchHoldActions(value, HoldRight));
        }
    }

    public PinchHoldAction HoldRight
    {
        get => _state?.PinchHoldRight ?? PinchHoldAction.NoiseControl;
        set
        {
            if (value != HoldRight)
                _session.Send(BudsCommand.SetPinchHoldActions(HoldLeft, value));
        }
    }

    public bool ShowCycleLeft => IsReady && HoldLeft == PinchHoldAction.NoiseControl;
    public bool ShowCycleRight => IsReady && HoldRight == PinchHoldAction.NoiseControl;
    public CycleOption[] CycleLeft => CycleOptions(_state?.NoiseCycleLeft ?? 0, cycle => (cycle, _state!.NoiseCycleRight));
    public CycleOption[] CycleRight => CycleOptions(_state?.NoiseCycleRight ?? 0, cycle => (_state!.NoiseCycleLeft, cycle));

    // General

    public bool AutoPause { get => Is(s => s.AutoPause); set => _session.Send(BudsCommand.SetAutoPause(value)); }
    public bool SeamlessConnection { get => Is(s => s.SeamlessConnection); set => _session.Send(BudsCommand.SetSeamlessConnection(value)); }
    public bool Sidetone { get => Is(s => s.Sidetone); set => _session.Send(BudsCommand.SetSidetone(value)); }
    public bool VoiceCommands { get => Is(s => s.VoiceCommands); set => _session.Send(BudsCommand.SetVoiceCommands(value)); }

    /// <summary>The search tone is loud, so it never starts while an earbud is in an ear.</summary>
    public bool CanFind => IsReady && !IsWorn;
    public string FindHint => IsWorn ? "Tire os fones do ouvido: o som é alto" : "Toca um som alto nos dois fones";
    public string FindAction => _isFinding ? "Parar" : "Tocar";

    // This app

    public bool StartsWithWindows
    {
        get => AppSettings.StartsWithWindows;
        set
        {
            AppSettings.StartsWithWindows = value;
            Notify();
        }
    }

    public bool ShowBatteryInTray
    {
        get => _settings.ShowBatteryInTray;
        set
        {
            _settings.ShowBatteryInTray = value;
            _settings.Save();
            Notify();
        }
    }

    /// <summary>Show only the battery and the noise modes in the panel.</summary>
    public bool IsCollapsed
    {
        get => _settings.IsCollapsed;
        set
        {
            _settings.IsCollapsed = value;
            _settings.Save();
            Notify();
            Notify(nameof(CollapseHint));
        }
    }

    public string CollapseHint => IsCollapsed ? "Mostrar controles" : "Recolher";

    public bool IsSolid { get => !IsGlass; set => SelectTheme(value, PanelTheme.Solid); }
    public bool IsGlass { get => _settings.Theme == PanelTheme.Glass; set => SelectTheme(value, PanelTheme.Glass); }

    /// <summary>How see-through the panel is, in percent. Each theme keeps its own value.</summary>
    public int Transparency
    {
        get => Math.Clamp(IsGlass ? _settings.GlassTransparency : _settings.Transparency, 0, (int)MaxTransparency);
        set
        {
            if (value == Transparency)
                return;
            if (IsGlass)
                _settings.GlassTransparency = value;
            else
                _settings.Transparency = value;
            _settings.Save();
            Notify();
            Notify(nameof(TransparencyText));
        }
    }

    public string TransparencyText => Transparency == 0 && IsSolid ? "Fundo sólido" : $"{Transparency}%";

    public bool AlwaysTakeOver
    {
        get => _settings.AlwaysTakeOver;
        set
        {
            _settings.AlwaysTakeOver = value;
            _settings.Save();
            Notify();
        }
    }

    public static string NameOf(NoiseMode mode) => mode switch
    {
        NoiseMode.Ambient => "Som ambiente",
        NoiseMode.Adaptive => "Adaptável",
        NoiseMode.Anc => "Ruído cancelado",
        _ => "Desativado",
    };

    /// <summary>Takes a new snapshot of the session. Call on the UI thread.</summary>
    public void Refresh()
    {
        Status = _session.Status;
        _state = _session.State;
        if (_isFinding && !CanFind)
        {
            // An earbud was put in, or the link is gone.
            _isFinding = false;
            _session.Send(BudsCommand.FindStop());
        }
        NotifyAll();
    }

    public void SetMode(NoiseMode mode) => _session.Send(BudsCommand.SetNoiseMode(mode));

    public void ToggleFind()
    {
        if (!CanFind)
            return;
        _isFinding = !_isFinding;
        _session.Send(_isFinding ? BudsCommand.FindStart() : BudsCommand.FindStop());
        NotifyAll();
    }

    public void TogglePower()
    {
        if (_session.DeviceAddress is not { } address)
            return;
        if (Status is LinkStatus.Connected or LinkStatus.Busy)
        {
            _session.LetDisconnect();
            Task.Run(() => AudioLink.Disconnect(address));
        }
        else
        {
            _session.Resume();
            Task.Run(() => AudioLink.Connect(address));
        }
    }

    public void TakeOver()
    {
        OfficialApp.Close();
        _session.Resume();
    }

    /// <summary>Brings the panel up to date when it opens, and takes the earbuds back once Samsung's app is gone.</summary>
    public void PanelOpening()
    {
        if (_session.IsReleased && DateTime.UtcNow - _handedOver > OfficialAppStart && !OfficialApp.IsRunning)
            _session.Resume();
        Refresh();
    }

    public void OpenOfficialApp()
    {
        _handedOver = DateTime.UtcNow;
        _session.Release();
        OfficialApp.Open();
    }

    private bool IsWorn => _state is { } s && (s.PlacementLeft == Placement.InEar || s.PlacementRight == Placement.InEar);

    private static string Percent(int? value) => value is > 0 ? $"{value}%" : "–";

    private bool Is(Func<BudsState, bool> read) => _state is { } state && read(state);

    private bool IsMode(NoiseMode mode) => IsReady && Mode == mode;

    private void SelectMode(bool selected, NoiseMode mode)
    {
        if (selected && mode != Mode)
            SetMode(mode);
    }

    private void SelectTheme(bool selected, PanelTheme theme)
    {
        if (!selected || theme == _settings.Theme)
            return;
        _settings.Theme = theme;
        _settings.Save();
        NotifyAll();
    }

    private void SendGestures(Func<Gestures, Gestures> change)
    {
        if (_state is { } s)
            _session.Send(BudsCommand.SetGestures(change(s.Gestures), s.QuickLaunch));
    }

    private CycleOption[] CycleOptions(NoiseCycle current, Func<NoiseCycle, (NoiseCycle Left, NoiseCycle Right)> withOtherSide)
    {
        return
        [
            Option("Desat.", NoiseCycle.Off), Option("Ambiente", NoiseCycle.Ambient),
            Option("Adapt.", NoiseCycle.Adaptive), Option("Cancelar", NoiseCycle.Anc),
        ];

        CycleOption Option(string name, NoiseCycle flag) => new(name, current.HasFlag(flag), () =>
        {
            var next = current ^ flag;
            // With fewer than two modes there would be nothing to cycle through.
            if (_state is not null && BitOperations.PopCount((uint)next) >= 2)
            {
                var (left, right) = withOtherSide(next);
                _session.Send(BudsCommand.SetNoiseCycles(left, right));
            }
            NotifyAll();
        });
    }

    private void RestartBandDelay()
    {
        _bandDelay.Stop();
        _bandDelay.Start();
    }

    private void SendBands()
    {
        _bandDelay.Stop();
        _settings.CustomBands = [.. Bands.Select(b => b.Gain)];
        _settings.Save();
        _session.SendCustomEqualizer(_settings.CustomBands);
    }

    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));

    /// <summary>An empty name makes WPF read every property again.</summary>
    private void NotifyAll() => Notify("");
}
