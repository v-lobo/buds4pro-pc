namespace BudsBar.Protocol;

public enum NoiseMode : byte { Off = 0, Anc = 1, Ambient = 2, Adaptive = 3 }

public enum Placement : byte { Disconnected = 0, InEar = 1, Outside = 2, InOpenCase = 3, InClosedCase = 4 }

/// <summary>Wire values of the equalizer setting. 6 is not used by the earbuds.</summary>
public enum EqualizerPreset : byte { Off = 0, BassBoost = 1, Soft = 2, Dynamic = 3, Clear = 4, TrebleBoost = 5, Custom = 7 }

/// <summary>What pinch-and-hold does on one earbud.</summary>
public enum PinchHoldAction : byte { VoiceAssistant = 1, NoiseControl = 2 }

/// <summary>Noise modes that pinch-and-hold cycles through on one earbud. The earbuds need at least two.</summary>
[Flags]
public enum NoiseCycle : byte { None = 0, Ambient = 1, Adaptive = 2, Off = 4, Anc = 8 }

public sealed record Gestures(
    bool SinglePinch, bool DoublePinch, bool TriplePinch, bool PinchHold,
    bool CallDoublePinch, bool CallPinchHold, bool Swipe)
{
    internal static Gestures FromMask(byte mask) => new(
        SinglePinch: (mask & 0x08) != 0,
        DoublePinch: (mask & 0x04) != 0,
        TriplePinch: (mask & 0x02) != 0,
        PinchHold: (mask & 0x01) != 0,
        CallDoublePinch: (mask & 0x10) != 0,
        CallPinchHold: (mask & 0x20) != 0,
        Swipe: (mask & 0x40) != 0);
}

/// <summary>Everything the earbuds report about themselves. Immutable; commands produce the next state.</summary>
public sealed record BudsState
{
    /// <summary>Case battery value that means "the case is not reporting".</summary>
    private const byte MaxBattery = 100;

    private const int MinPayload = 54;

    /// <summary>Second byte of the full status on a Galaxy Buds4 Pro. Other models use other layouts.</summary>
    public const byte Buds4ProModel = 13;

    public int BatteryLeft { get; init; }
    public int BatteryRight { get; init; }

    /// <summary>Null while the case is closed or away: it only reports with an earbud inside.</summary>
    public int? BatteryCase { get; init; }

    public bool ChargingLeft { get; init; }
    public bool ChargingRight { get; init; }
    public bool ChargingCase { get; init; }
    public Placement PlacementLeft { get; init; }
    public Placement PlacementRight { get; init; }

    public NoiseMode NoiseMode { get; init; }

    /// <summary>0 to 4.</summary>
    public byte AmbientVolume { get; init; }

    /// <summary>0 to 4.</summary>
    public byte AncLevel { get; init; }

    public bool DetectConversations { get; init; }

    /// <summary>0, 1 and 2 stand for 5, 10 and 15 seconds.</summary>
    public byte DetectConversationsDuration { get; init; }

    public bool AncWithOneEarbud { get; init; }
    public bool AdaptiveVolume { get; init; }
    public bool SirenDetect { get; init; }
    public bool LoudSoundReduction { get; init; }

    /// <summary>Has to be echoed when <see cref="LoudSoundReduction"/> changes. Null if the firmware does not report it.</summary>
    public byte? AdaptiveResponseLevel { get; init; }

    public EqualizerPreset Equalizer { get; init; }
    public bool AdaptiveEq { get; init; }

    /// <summary>0 is left, 16 centre, 32 right.</summary>
    public byte StereoBalance { get; init; }

    public Gestures Gestures { get; init; } = Gestures.FromMask(0);

    /// <summary>Has to be echoed when <see cref="Gestures"/> change.</summary>
    public byte QuickLaunch { get; init; }

    public PinchHoldAction PinchHoldLeft { get; init; }
    public PinchHoldAction PinchHoldRight { get; init; }
    public NoiseCycle NoiseCycleLeft { get; init; }
    public NoiseCycle NoiseCycleRight { get; init; }

    public bool AutoPause { get; init; }
    public bool SeamlessConnection { get; init; }
    public bool Sidetone { get; init; }
    public bool VoiceCommands { get; init; }

    /// <summary>Reads the full status the earbuds send right after connecting. Null if it is too short to trust.</summary>
    public static BudsState? FromExtendedStatus(byte[] p)
    {
        if (p.Length < MinPayload)
            return null;

        return new BudsState
        {
            BatteryLeft = p[2],
            BatteryRight = p[3],
            PlacementLeft = (Placement)(p[6] >> 4),
            PlacementRight = (Placement)(p[6] & 0x0F),
            BatteryCase = CaseBattery(p[7]),
            Equalizer = (EqualizerPreset)p[9],
            Gestures = Gestures.FromMask(p[10]),
            PinchHoldLeft = (PinchHoldAction)(p[11] >> 4),
            PinchHoldRight = (PinchHoldAction)(p[11] & 0x0F),
            NoiseMode = (NoiseMode)p[12],
            SeamlessConnection = p[19] == 0,
            NoiseCycleLeft = (NoiseCycle)(p[21] >> 4),
            NoiseCycleRight = (NoiseCycle)(p[21] & 0x0F),
            AmbientVolume = p[23],
            AncLevel = p[24],
            StereoBalance = p[25],
            DetectConversations = p[26] == 1,
            DetectConversationsDuration = p[27] <= 2 ? p[27] : (byte)1,
            AncWithOneEarbud = p[28] == 1,
            Sidetone = p[33] == 1,
            ChargingLeft = (p[43] & 0x10) != 0,
            ChargingRight = (p[43] & 0x04) != 0,
            ChargingCase = (p[43] & 0x01) != 0,
            AutoPause = p[46] == 1,
            VoiceCommands = p[47] == 1,
            AdaptiveEq = p[49] == 1,
            AdaptiveVolume = p[50] == 1,
            QuickLaunch = p[51],
            SirenDetect = p[52] == 1,
            LoudSoundReduction = p.Length >= 62 && p[60] == 1,
            AdaptiveResponseLevel = p.Length >= 62 ? p[61] : null,
        };
    }

    /// <summary>Applies the short status sent when battery, charging or placement change.</summary>
    public BudsState WithStatus(byte[] p) => p.Length < 7 ? this : this with
    {
        BatteryLeft = p[1],
        BatteryRight = p[2],
        PlacementLeft = (Placement)(p[5] >> 4),
        PlacementRight = (Placement)(p[5] & 0x0F),
        BatteryCase = CaseBattery(p[6]),
        ChargingLeft = p.Length > 7 ? (p[7] & 0x10) != 0 : ChargingLeft,
        ChargingRight = p.Length > 7 ? (p[7] & 0x04) != 0 : ChargingRight,
        ChargingCase = p.Length > 7 ? (p[7] & 0x01) != 0 : ChargingCase,
    };

    private static int? CaseBattery(byte value) => value is > 0 and <= MaxBattery ? value : null;
}
