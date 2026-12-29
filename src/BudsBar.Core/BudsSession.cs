using System.Text;
using BudsBar.Bluetooth;
using BudsBar.Protocol;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace BudsBar;

public enum LinkStatus
{
    /// <summary>No paired Buds4 Pro, or Bluetooth is off.</summary>
    NotFound,
    /// <summary>Paired, but not connected to this PC.</summary>
    Disconnected,
    Connecting,
    Connected,
    /// <summary>Another app on this PC, usually Samsung's, holds the control channel.</summary>
    Busy,
}

/// <summary>
/// Finds the earbuds, keeps the control channel open while they are connected and reports their state.
/// <see cref="Changed"/> is raised on a background thread.
/// </summary>
public sealed class BudsSession : IDisposable
{
    private const byte VersionInfo = 0x68;
    private const string ModelName = "Buds4 Pro";
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FirstStatusTimeout = TimeSpan.FromSeconds(8);

    private readonly Lock _gate = new();
    private readonly StateTracker _tracker = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly HashSet<ulong> _otherModels = [];
    private StreamSocket? _socket;
    private volatile bool _released;
    private volatile bool _waitForReconnect;

    public event Action? Changed;

    public LinkStatus Status { get; private set; } = LinkStatus.NotFound;
    public string? DeviceName { get; private set; }

    /// <summary>Set it to the earbuds used last time, so that they are recognized before they connect.</summary>
    public ulong? DeviceAddress { get; set; }

    public string? Firmware { get; private set; }

    /// <summary>
    /// The custom curve to restore. The earbuds forget it when they restart and whenever the noise mode changes.
    /// </summary>
    public IReadOnlyList<int>? CustomBands { get; set; }

    /// <summary>Whether the channel was given to another app on purpose.</summary>
    public bool IsReleased => _released;

    public BudsState? State { get { lock (_gate) return _tracker.Current; } }
    public bool IsSyncing { get { lock (_gate) return _tracker.IsSyncing; } }

    public void Start() => _ = Task.Run(RunAsync);

    public void Send(BudsCommand command)
    {
        TimeSpan wait;
        lock (_gate)
        {
            if (_socket is null || _tracker.Current is null)
                return;
            wait = _tracker.Sent(command, DateTimeOffset.UtcNow);
        }
        Changed?.Invoke();
        _ = WriteAsync(command);
        _ = ExpireAfterAsync(wait);
    }

    public void SendCustomEqualizer(IReadOnlyList<int> bands)
    {
        CustomBands = bands;
        Send(BudsCommand.SetCustomBands(bands));
        Send(BudsCommand.SetEqualizer(EqualizerPreset.Custom));
    }

    /// <summary>Lets go of the channel so another app can use it, until <see cref="Resume"/>.</summary>
    public void Release()
    {
        _released = true;
        CloseSocket();
    }

    public void Resume()
    {
        _released = false;
        _waitForReconnect = false;
        Wake();
    }

    /// <summary>Closes the channel and stays away until the earbuds have disconnected from this PC and come back.</summary>
    public void LetDisconnect()
    {
        _waitForReconnect = true;
        CloseSocket();
    }

    public void Dispose()
    {
        _stop.Cancel();
        CloseSocket();
    }

    private async Task RunAsync()
    {
        IReadOnlyList<BudsDevice> paired = [];
        var searchedAt = DateTime.MinValue;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                // Known devices report their connection by themselves. Searching only finds newly paired ones.
                if (!paired.Any(d => d.IsConnected) && DateTime.UtcNow - searchedAt > SearchInterval)
                {
                    paired = await BudsDevice.FindPairedAsync();
                    searchedAt = DateTime.UtcNow;
                    // Each search leaves Windows handles behind for the garbage collector, which hardly runs in an idle app.
                    GC.Collect(1);
                }

                var device = Choose(paired);
                if (device is not null)
                {
                    DeviceName = device.Name;
                    DeviceAddress = device.Address;
                }

                if (device is null)
                {
                    SetStatus(LinkStatus.NotFound);
                }
                else if (!device.IsConnected)
                {
                    _waitForReconnect = false;
                    SetStatus(LinkStatus.Disconnected);
                }
                else if (_released)
                {
                    SetStatus(LinkStatus.Busy);
                }
                else if (_waitForReconnect)
                {
                    SetStatus(LinkStatus.Disconnected);
                }
                else
                {
                    if (Status != LinkStatus.Busy)
                        SetStatus(LinkStatus.Connecting);
                    await RunConnectionAsync(device);
                }
            }
            catch (ChannelBusyException)
            {
                SetStatus(LinkStatus.Busy);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Radio off, out of range, or the earbuds are not ready yet. Try again.
                System.Diagnostics.Debug.WriteLine(e);
            }

            await _wake.WaitAsync(RetryDelay).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Any connected earbuds may be a renamed Buds4 Pro, so those are worth asking. While nothing is connected,
    /// only earbuds known to be the right model count: the connect button must not wake up another pair.
    /// </summary>
    private BudsDevice? Choose(IReadOnlyList<BudsDevice> paired)
    {
        var usable = paired.Where(d => !_otherModels.Contains(d.Address)).ToList();
        return usable.FirstOrDefault(d => d.IsConnected && d.Address == DeviceAddress)
            ?? usable.FirstOrDefault(d => d.IsConnected)
            ?? usable.FirstOrDefault(d => d.Address == DeviceAddress)
            ?? usable.FirstOrDefault(d => d.Name.Contains(ModelName, StringComparison.OrdinalIgnoreCase));
    }

    private async Task RunConnectionAsync(BudsDevice device)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(FirstStatusTimeout);
        using var socket = await device.OpenControlChannelAsync(timeout.Token);
        // Closes a channel that opens but never says anything.
        using var watchdog = timeout.Token.Register(socket.Dispose);

        lock (_gate)
            _socket = socket;
        try
        {
            using var input = new DataReader(socket.InputStream) { InputStreamOptions = InputStreamOptions.Partial };
            var reader = new PacketReader();
            while (await input.LoadAsync(1024) is var count and > 0)
            {
                var bytes = new byte[count];
                input.ReadBytes(bytes);
                foreach (var packet in reader.Append(bytes))
                {
                    if (packet.Id == MsgId.ExtendedStatusUpdated && packet.Payload is [_, not BudsState.Buds4ProModel, ..])
                    {
                        _otherModels.Add(device.Address);
                        Wake();
                        return;
                    }
                    Handle(packet);
                    if (Status == LinkStatus.Connected)
                        timeout.CancelAfter(Timeout.InfiniteTimeSpan);
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _socket = null;
                _tracker.Reset();
            }
            SetStatus(LinkStatus.Disconnected);
        }
    }

    private void Handle(Packet packet)
    {
        BudsState? before, after;
        lock (_gate)
        {
            before = _tracker.Current;
            _tracker.Received(packet);
            after = _tracker.Current;
            if (packet.Id == VersionInfo)
                Firmware = ReadFirmware(packet.Payload);
        }

        if (after is null)
            return;
        if (Status != LinkStatus.Connected)
            Status = LinkStatus.Connected;
        Changed?.Invoke();

        var modeSettled = packet.Id is MsgId.NoiseControlUpdated || packet is { Id: MsgId.Ack, Payload: [MsgId.NoiseControl, ..] };
        if ((before is null || modeSettled) && after.Equalizer == EqualizerPreset.Custom && CustomBands is { } bands)
            SendCustomEqualizer(bands);
    }

    private async Task WriteAsync(BudsCommand command)
    {
        await _writeLock.WaitAsync();
        try
        {
            StreamSocket? socket;
            lock (_gate)
                socket = _socket;
            if (socket is null)
                return;
            using var output = new DataWriter(socket.OutputStream);
            output.WriteBytes(new Packet(command.Id, command.Payload).Encode());
            await output.StoreAsync();
            output.DetachStream();
        }
        catch (Exception e)
        {
            // The read loop notices the lost connection and the unconfirmed change expires.
            System.Diagnostics.Debug.WriteLine(e);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ExpireAfterAsync(TimeSpan wait)
    {
        await Task.Delay(wait + TimeSpan.FromMilliseconds(20));
        bool changed;
        lock (_gate)
            changed = _tracker.Expire(DateTimeOffset.UtcNow);
        if (changed)
            Changed?.Invoke();
    }

    /// <summary>Two format bytes, then a zero-padded ASCII version per earbud.</summary>
    private static string? ReadFirmware(byte[] payload)
    {
        if (payload.Length < 3)
            return null;
        var text = payload.AsSpan(2);
        var end = text.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? text : text[..end]);
    }

    private void SetStatus(LinkStatus status)
    {
        if (Status == status)
            return;
        Status = status;
        Changed?.Invoke();
    }

    private void CloseSocket()
    {
        lock (_gate)
            _socket?.Dispose();
        Wake();
    }

    private void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { /* Already awake. */ }
    }
}
