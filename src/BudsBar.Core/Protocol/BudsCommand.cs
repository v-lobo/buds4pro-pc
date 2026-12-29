namespace BudsBar.Protocol;

/// <summary>
/// A setting change: what to send and what the state looks like once the earbuds accept it.
/// Payload layouts were checked on a Galaxy Buds4 Pro (R640).
/// </summary>
public sealed record BudsCommand(byte Id, byte[] Payload, Func<BudsState, BudsState> Apply)
{
    /// <summary>The firmware carries these out but never acknowledges them.</summary>
    public bool IsSilent => Id is MsgId.AdaptiveEq or MsgId.PinchHoldAction;

    public const byte MaxLevel = 4;
    public const byte MaxBalance = 32;
    public const int BandCount = 9;
    public const int MaxGain = 10;

    public static BudsCommand SetNoiseMode(NoiseMode mode) =>
        new(MsgId.NoiseControl, [(byte)mode], s => s with { NoiseMode = mode });

    public static BudsCommand SetAmbientVolume(byte level) =>
        new(MsgId.AmbientVolume, [Limit(level, MaxLevel)], s => s with { AmbientVolume = Limit(level, MaxLevel) });

    public static BudsCommand SetAncLevel(byte level) =>
        new(MsgId.AncLevel, [Limit(level, MaxLevel)], s => s with { AncLevel = Limit(level, MaxLevel) });

    public static BudsCommand SetDetectConversations(bool on) =>
        new(MsgId.DetectConversations, [Bit(on)], s => s with { DetectConversations = on });

    public static BudsCommand SetDetectConversationsDuration(byte duration) =>
        new(MsgId.DetectConversationsDuration, [Limit(duration, 2)], s => s with { DetectConversationsDuration = Limit(duration, 2) });

    public static BudsCommand SetAncWithOneEarbud(bool on) =>
        new(MsgId.AncWithOneEarbud, [Bit(on)], s => s with { AncWithOneEarbud = on });

    public static BudsCommand SetAdaptiveVolume(bool on) =>
        new(MsgId.AdaptiveVolume, [Bit(on)], s => s with { AdaptiveVolume = on });

    public static BudsCommand SetSirenDetect(bool on) =>
        new(MsgId.SirenDetect, [Bit(on)], s => s with { SirenDetect = on });

    public static BudsCommand SetLoudSoundReduction(byte responseLevel, bool on) =>
        new(MsgId.NoiseMonitor, [responseLevel, Bit(on), 0], s => s with { LoudSoundReduction = on });

    public static BudsCommand SetEqualizer(EqualizerPreset preset) =>
        new(MsgId.Equalizer, [(byte)preset], s => s with { Equalizer = preset });

    /// <summary>Uploads the custom curve. It is only audible while <see cref="EqualizerPreset.Custom"/> is selected.</summary>
    public static BudsCommand SetCustomBands(IReadOnlyList<int> gains)
    {
        if (gains.Count != BandCount)
            throw new ArgumentException($"Expected {BandCount} bands", nameof(gains));
        var bytes = gains.Select(g => (byte)(sbyte)Math.Clamp(g, -MaxGain, MaxGain));
        return new(MsgId.CustomEqualizer, [BandCount, .. bytes], s => s);
    }

    public static BudsCommand SetAdaptiveEq(bool on) =>
        new(MsgId.AdaptiveEq, [Bit(on)], s => s with { AdaptiveEq = on });

    public static BudsCommand SetStereoBalance(byte balance) =>
        new(MsgId.StereoBalance, [Limit(balance, MaxBalance)], s => s with { StereoBalance = Limit(balance, MaxBalance) });

    /// <summary>The firmware always turns <see cref="Gestures.PinchHold"/> back on, so it is sent as on.</summary>
    public static BudsCommand SetGestures(Gestures g, byte quickLaunch) =>
        new(MsgId.Gestures,
            [1, Bit(g.SinglePinch), Bit(g.DoublePinch), Bit(g.TriplePinch), 1,
             Bit(g.CallDoublePinch), Bit(g.CallPinchHold), Bit(g.Swipe), quickLaunch, 1],
            s => s with { Gestures = g with { PinchHold = true } });

    public static BudsCommand SetPinchHoldActions(PinchHoldAction left, PinchHoldAction right) =>
        new(MsgId.PinchHoldAction, [(byte)left, (byte)right], s => s with { PinchHoldLeft = left, PinchHoldRight = right });

    public static BudsCommand SetNoiseCycles(NoiseCycle left, NoiseCycle right) =>
        new(MsgId.PinchHoldNoiseCycle, [(byte)left, (byte)right], s => s with { NoiseCycleLeft = left, NoiseCycleRight = right });

    public static BudsCommand SetAutoPause(bool on) =>
        new(MsgId.AutoPause, [Bit(on)], s => s with { AutoPause = on });

    /// <summary>The wire value is inverted: 0 turns automatic switching on.</summary>
    public static BudsCommand SetSeamlessConnection(bool on) =>
        new(MsgId.SeamlessConnection, [Bit(!on)], s => s with { SeamlessConnection = on });

    public static BudsCommand SetSidetone(bool on) =>
        new(MsgId.Sidetone, [Bit(on)], s => s with { Sidetone = on });

    public static BudsCommand SetVoiceCommands(bool on) =>
        new(MsgId.VoiceCommands, [1, Bit(on)], s => s with { VoiceCommands = on });

    public static BudsCommand FindStart() => new(MsgId.FindStart, [], s => s);
    public static BudsCommand FindStop() => new(MsgId.FindStop, [], s => s);

    private static byte Bit(bool on) => (byte)(on ? 1 : 0);
    private static byte Limit(byte value, byte max) => Math.Min(value, max);
}
