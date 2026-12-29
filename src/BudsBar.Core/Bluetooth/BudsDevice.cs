using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;

namespace BudsBar.Bluetooth;

/// <summary>Thrown when another program on this PC already holds the control channel.</summary>
public sealed class ChannelBusyException(Exception inner) : Exception("The control channel is in use by another app", inner);

/// <summary>A paired pair of earbuds that offers Samsung's control channel.</summary>
public sealed class BudsDevice(BluetoothDevice device)
{
    private static readonly RfcommServiceId ControlService =
        RfcommServiceId.FromUuid(new Guid("2e73a4ad-332d-41fc-90e2-16bef06523f2"));

    /// <summary>WSAEADDRINUSE: Windows allows one client per service.</summary>
    private const int AddressInUse = unchecked((int)0x80072740);

    public string Name => device.Name;
    public ulong Address => device.BluetoothAddress;
    public bool IsConnected => device.ConnectionStatus == BluetoothConnectionStatus.Connected;

    public static async Task<IReadOnlyList<BudsDevice>> FindPairedAsync()
    {
        var found = new List<BudsDevice>();
        foreach (var info in await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true)))
        {
            var device = await BluetoothDevice.FromIdAsync(info.Id);
            if (device is null)
                continue;
            var services = await device.GetRfcommServicesForIdAsync(ControlService, BluetoothCacheMode.Cached);
            if (services.Services.Count > 0)
                found.Add(new BudsDevice(device));
        }
        return found;
    }

    public async Task<StreamSocket> OpenControlChannelAsync(CancellationToken cancel)
    {
        var result = await device.GetRfcommServicesForIdAsync(ControlService, BluetoothCacheMode.Uncached).AsTask(cancel);
        if (result.Services.Count == 0)
            throw new IOException($"Control service not available ({result.Error})");

        var service = result.Services[0];
        var socket = new StreamSocket();
        try
        {
            await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(cancel);
            return socket;
        }
        catch (Exception e)
        {
            socket.Dispose();
            if (e.HResult == AddressInUse)
                throw new ChannelBusyException(e);
            throw;
        }
    }
}
