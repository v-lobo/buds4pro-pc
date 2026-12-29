using System.Runtime.InteropServices;

namespace BudsBar.Bluetooth;

/// <summary>
/// Connects or disconnects the earbuds' audio, like the button in Windows' Bluetooth settings.
/// Windows has no public Bluetooth call for this; the audio driver offers it as a one-shot property.
/// </summary>
public static class AudioLink
{
    private const int All = 2;
    private const int AnyState = 0xF;
    private const int ClsCtxAll = 23;
    private const uint PropertyGet = 1;

    private static readonly Guid BtAudioProperties = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
    private static readonly PropertyKey ContainerId = new(new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);

    public static bool Connect(ulong address) => Request(address, id: 0);
    public static bool Disconnect(ulong address) => Request(address, id: 1);

    /// <returns>Whether at least one audio profile accepted the request. The link itself changes moments later.</returns>
    private static bool Request(ulong address, uint id)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(All, AnyState, out var endpoints));
        endpoints.GetCount(out var count);

        // Only the stereo endpoint names the Bluetooth address. The hands-free ones share its container id.
        var candidates = new List<(string AdapterId, Guid Container)>();
        for (uint i = 0; i < count; i++)
        {
            if (endpoints.Item(i, out var endpoint) == 0 && AdapterOf(endpoint) is { } adapter)
                candidates.Add((adapter, ContainerOf(endpoint)));
        }

        var hex = address.ToString("x12");
        var container = candidates.FirstOrDefault(c => c.AdapterId.Contains(hex, StringComparison.OrdinalIgnoreCase)).Container;
        if (container == Guid.Empty)
            return false;

        var accepted = false;
        foreach (var adapterId in candidates.Where(c => c.Container == container).Select(c => c.AdapterId).Distinct())
        {
            if (enumerator.GetDevice(adapterId, out var adapter) != 0 ||
                adapter.Activate(typeof(IKsControl).GUID, ClsCtxAll, 0, out var control) != 0)
                continue;
            var property = new KsProperty(BtAudioProperties, id, PropertyGet);
            accepted |= ((IKsControl)control).KsProperty(ref property, Marshal.SizeOf<KsProperty>(), 0, 0, out _) == 0;
        }
        return accepted;
    }

    private static string? AdapterOf(IMMDevice endpoint)
    {
        if (endpoint.Activate(typeof(IDeviceTopology).GUID, ClsCtxAll, 0, out var topology) != 0 ||
            ((IDeviceTopology)topology).GetConnector(0, out var connector) != 0 ||
            connector.GetDeviceIdConnectedTo(out var id) != 0)
            return null;
        return id.Contains("bth", StringComparison.OrdinalIgnoreCase) ? id : null;
    }

    private static Guid ContainerOf(IMMDevice endpoint)
    {
        if (endpoint.OpenPropertyStore(0, out var store) != 0)
            return Guid.Empty;
        var key = ContainerId;
        if (store.GetValue(ref key, out var value) != 0)
            return Guid.Empty;
        try
        {
            return value is { Type: 72 /* VT_CLSID */ } && value.Pointer != 0 ? Marshal.PtrToStructure<Guid>(value.Pointer) : Guid.Empty;
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid Format, int Id);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct KsProperty(Guid Set, uint Id, uint Flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type;
        private readonly ushort _reserved1, _reserved2, _reserved3;
        public nint Pointer;
        private readonly nint _rest;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(in Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out uint count);
        [PreserveSig] int GetConnector(uint index, out IConnector connector);
    }

    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        [PreserveSig] int GetType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(IConnector other);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected([MarshalAs(UnmanagedType.Bool)] out bool connected);
        [PreserveSig] int GetConnectedTo(out IConnector other);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KsProperty property, int propertyLength, nint data, int dataLength, out int returned);
    }
}
