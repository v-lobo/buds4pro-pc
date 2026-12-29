using BudsBar.Protocol;

namespace BudsBar;

/// <summary>
/// Keeps the state the user should see: what the earbuds confirmed, plus changes that were sent and not answered yet.
/// A change the earbuds never confirm disappears again, so the panel cannot drift away from the device.
/// </summary>
public sealed class StateTracker
{
    internal static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(2.5);

    /// <summary>How long a silent command shields its value from the outdated status the firmware sends right after it.</summary>
    internal static readonly TimeSpan SilentHold = TimeSpan.FromSeconds(1.5);

    private readonly record struct Pending(BudsCommand Command, DateTimeOffset Deadline);

    private readonly List<Pending> _pending = [];
    private BudsState? _confirmed;

    public BudsState? Current =>
        _confirmed is null ? null : _pending.Aggregate(_confirmed, (state, p) => p.Command.Apply(state));

    public bool IsSyncing => _pending.Count > 0;

    /// <returns>How long to wait before calling <see cref="Expire"/> for this command.</returns>
    public TimeSpan Sent(BudsCommand command, DateTimeOffset now)
    {
        // A newer value for the same setting replaces the one still in flight.
        _pending.RemoveAll(p => p.Command.Id == command.Id);
        var wait = command.IsSilent ? SilentHold : AckTimeout;
        _pending.Add(new(command, now + wait));
        return wait;
    }

    public void Received(Packet packet)
    {
        if (packet.IsFragment)
            return;

        switch (packet.Id)
        {
            case MsgId.ExtendedStatusUpdated when BudsState.FromExtendedStatus(packet.Payload) is { } full:
                _confirmed = full with { BatteryCase = full.BatteryCase ?? _confirmed?.BatteryCase };
                break;
            case MsgId.StatusUpdated when _confirmed is not null:
                var updated = _confirmed.WithStatus(packet.Payload);
                _confirmed = updated with { BatteryCase = updated.BatteryCase ?? _confirmed.BatteryCase };
                break;
            case MsgId.NoiseControlUpdated when _confirmed is not null && packet.Payload.Length > 0:
                _confirmed = _confirmed with { NoiseMode = (NoiseMode)packet.Payload[0] };
                break;
            case MsgId.Ack when packet.Payload.Length > 0:
                Acknowledge(packet.Payload[0], packet.Payload.AsSpan(1));
                break;
        }
    }

    /// <summary>Settles commands whose time is up. Returns whether anything changed.</summary>
    public bool Expire(DateTimeOffset now)
    {
        var due = _pending.Where(p => p.Deadline <= now).ToList();
        foreach (var p in due)
        {
            _pending.Remove(p);
            if (p.Command.IsSilent && _confirmed is not null)
                _confirmed = p.Command.Apply(_confirmed);
        }
        return due.Count > 0;
    }

    public void Reset()
    {
        _confirmed = null;
        _pending.Clear();
    }

    private void Acknowledge(byte id, ReadOnlySpan<byte> echo)
    {
        for (var i = 0; i < _pending.Count; i++)
        {
            var command = _pending[i].Command;
            // The echo carries the accepted value. An older value belongs to a command that was replaced.
            if (command.Id != id || !echo.SequenceEqual(command.Payload))
                continue;
            _pending.RemoveAt(i);
            if (_confirmed is not null)
                _confirmed = command.Apply(_confirmed);
            return;
        }
    }
}
