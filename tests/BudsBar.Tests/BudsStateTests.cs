using BudsBar.Protocol;

namespace BudsBar.Tests;

public class BudsStateTests
{
    [Fact]
    public void Reads_a_recorded_status()
    {
        var state = BudsState.FromExtendedStatus(Samples.FullStatus)!;

        Assert.Equal((80, 84, (int?)null), (state.BatteryLeft, state.BatteryRight, state.BatteryCase));
        Assert.Equal((Placement.InEar, Placement.InEar), (state.PlacementLeft, state.PlacementRight));
        Assert.Equal(NoiseMode.Anc, state.NoiseMode);
        Assert.Equal((4, 4), (state.AmbientVolume, state.AncLevel));
        Assert.Equal(EqualizerPreset.Off, state.Equalizer);
        Assert.True(state.AdaptiveEq);
        Assert.True(state.SeamlessConnection);
        Assert.Equal(16, state.StereoBalance);
        Assert.Equal((PinchHoldAction.NoiseControl, PinchHoldAction.NoiseControl), (state.PinchHoldLeft, state.PinchHoldRight));
        Assert.Equal(NoiseCycle.Anc | NoiseCycle.Ambient, state.NoiseCycleLeft);
        Assert.Equal((byte?)1, state.AdaptiveResponseLevel);
        Assert.Equal(new Gestures(true, true, true, true, true, true, true), state.Gestures);
    }

    [Fact]
    public void Reads_changed_settings()
    {
        var state = BudsState.FromExtendedStatus(Samples.ChangedStatus)!;

        Assert.Equal((NoiseMode.Ambient, 3), (state.NoiseMode, state.AmbientVolume));
        Assert.False(state.Gestures.TriplePinch);
        Assert.True(state.Gestures.DoublePinch);
        Assert.Equal((PinchHoldAction.VoiceAssistant, PinchHoldAction.NoiseControl), (state.PinchHoldLeft, state.PinchHoldRight));
        Assert.False(state.AdaptiveEq);
    }

    [Fact]
    public void Short_status_only_touches_battery_and_placement()
    {
        var before = BudsState.FromExtendedStatus(Samples.FullStatus)!;

        var after = before.WithStatus(Samples.ShortStatus);

        Assert.Equal(before with { BatteryCase = 0x37 }, after);
    }

    [Fact]
    public void Rejects_a_status_that_is_too_short() =>
        Assert.Null(BudsState.FromExtendedStatus(Samples.FullStatus[..40]));

    [Fact]
    public void Custom_bands_are_signed_and_limited() =>
        Assert.Equal([9, 10, 0xF6, 0, 1, 0xFF, 0, 0, 0, 0], BudsCommand.SetCustomBands([99, -99, 0, 1, -1, 0, 0, 0, 0]).Payload);

    [Fact]
    public void Gestures_always_keep_pinch_and_hold_on()
    {
        var none = new Gestures(false, false, false, false, false, false, false);

        Assert.Equal([1, 0, 0, 0, 1, 0, 0, 0, 5, 1], BudsCommand.SetGestures(none, quickLaunch: 5).Payload);
    }
}
