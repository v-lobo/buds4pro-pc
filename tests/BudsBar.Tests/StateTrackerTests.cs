using BudsBar.Protocol;

namespace BudsBar.Tests;

public class StateTrackerTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;

    private static StateTracker Connected()
    {
        var tracker = new StateTracker();
        tracker.Received(Samples.Full());
        return tracker;
    }

    private static Packet Ack(BudsCommand command) => new(MsgId.Ack, [command.Id, .. command.Payload]);

    [Fact]
    public void A_change_shows_at_once_and_settles_when_acknowledged()
    {
        var tracker = Connected();
        var command = BudsCommand.SetNoiseMode(NoiseMode.Ambient);

        tracker.Sent(command, Start);
        Assert.Equal(NoiseMode.Ambient, tracker.Current!.NoiseMode);
        Assert.True(tracker.IsSyncing);

        tracker.Received(Ack(command));
        Assert.Equal(NoiseMode.Ambient, tracker.Current!.NoiseMode);
        Assert.False(tracker.IsSyncing);
    }

    [Fact]
    public void A_change_that_is_never_acknowledged_is_undone()
    {
        var tracker = Connected();
        tracker.Sent(BudsCommand.SetNoiseMode(NoiseMode.Ambient), Start);

        Assert.False(tracker.Expire(Start + TimeSpan.FromSeconds(1)));
        Assert.True(tracker.Expire(Start + StateTracker.AckTimeout));

        Assert.Equal(NoiseMode.Anc, tracker.Current!.NoiseMode);
    }

    [Fact]
    public void Answers_to_older_slider_positions_do_not_move_it_back()
    {
        var tracker = Connected();
        BudsCommand first = BudsCommand.SetAncLevel(1), last = BudsCommand.SetAncLevel(2);
        tracker.Sent(first, Start);
        tracker.Sent(last, Start);

        tracker.Received(Ack(first));
        Assert.Equal(2, tracker.Current!.AncLevel);
        Assert.True(tracker.IsSyncing);

        tracker.Received(Ack(last));
        Assert.Equal(2, tracker.Current!.AncLevel);
        Assert.False(tracker.IsSyncing);
    }

    [Fact]
    public void Silent_commands_survive_the_outdated_status_that_follows_them()
    {
        var tracker = Connected();
        tracker.Sent(BudsCommand.SetAdaptiveEq(false), Start);

        // The firmware answers with a full status that still has the old value.
        tracker.Received(Samples.Full());
        Assert.False(tracker.Current!.AdaptiveEq);

        tracker.Expire(Start + StateTracker.SilentHold);
        Assert.False(tracker.Current!.AdaptiveEq);
        Assert.False(tracker.IsSyncing);
    }

    [Fact]
    public void Follows_mode_changes_made_on_the_earbuds()
    {
        var tracker = Connected();

        tracker.Received(new Packet(MsgId.NoiseControlUpdated, [(byte)NoiseMode.Adaptive, 0]));

        Assert.Equal(NoiseMode.Adaptive, tracker.Current!.NoiseMode);
    }

    [Fact]
    public void Remembers_the_case_battery_while_the_case_is_silent()
    {
        var tracker = Connected();
        tracker.Received(new Packet(MsgId.StatusUpdated, Samples.ShortStatus));
        Assert.Equal(55, tracker.Current!.BatteryCase);

        tracker.Received(Samples.Full());

        Assert.Equal(55, tracker.Current!.BatteryCase);
    }
}
