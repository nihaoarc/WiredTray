using System;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

internal static class Adapters
{
    // MIB_IF_ROW2 from netioapi.h. Reserve the entire native row, including
    // the physical addresses and 64-bit statistics that we do not marshal.
    [StructLayout(LayoutKind.Explicit, Size = 1352)]
    struct IfRow
    {
        [FieldOffset(0)] public ulong Luid;
        [FieldOffset(1140)] public uint PhysicalMedium;
        [FieldOffset(1152)] public byte Flags;
    }

    const byte Hardware = 0x01, Filter = 0x02, NotConnected = 0x10, Endpoint = 0x80;
    const uint Bluetooth = 10; // NdisPhysicalMediumBluetooth

    [DllImport("iphlpapi.dll")]
    static extern uint ConvertInterfaceGuidToLuid(ref Guid guid, out ulong luid);
    [DllImport("iphlpapi.dll")]
    static extern uint GetIfEntry2(ref IfRow row);

    // WLAN_INTERFACE_INFO contains a GUID, WCHAR[256] and WLAN_INTERFACE_STATE.
    [StructLayout(LayoutKind.Explicit, Size = 532)]
    struct WlanInfo
    {
        [FieldOffset(0)] public Guid Guid;
        [FieldOffset(528)] public uint State;
    }

    [DllImport("wlanapi.dll")]
    static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")]
    static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr interfaces);
    [DllImport("wlanapi.dll")]
    static extern void WlanFreeMemory(IntPtr memory);
    [DllImport("wlanapi.dll")]
    static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

    // Some Wi-Fi Direct ports share their parent radio's hardware flags.
    // Match associated WLAN stations without scanning or querying any SSID.
    static List<Guid> ConnectedStations()
    {
        var stations = new List<Guid>();
        IntPtr handle;
        uint version;
        if (WlanOpenHandle(2, IntPtr.Zero, out version, out handle) != 0) return null;
        try
        {
            IntPtr list;
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out list) != 0) return null;
            try
            {
                int count = Marshal.ReadInt32(list);
                int stride = Marshal.SizeOf(typeof(WlanInfo));
                // The list starts with two DWORDs (count and index).
                for (int i = 0; i < count; i++)
                {
                    var ptr = IntPtr.Add(list, 8 + i * stride);
                    var info = (WlanInfo)Marshal.PtrToStructure(ptr, typeof(WlanInfo));
                    if (info.State == 1) stations.Add(info.Guid); // wlan_interface_state_connected
                }
            }
            finally { WlanFreeMemory(list); }
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }
        return stations;
    }

    internal static List<NetworkInterface> GetPhysical()
    {
        var result = new List<NetworkInterface>();
        List<Guid> stations = null;
        bool checkedStations = false;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            var kind = nic.NetworkInterfaceType;
            bool wifi = kind == NetworkInterfaceType.Wireless80211;
            if (!wifi && kind != NetworkInterfaceType.Ethernet &&
                kind != NetworkInterfaceType.GigabitEthernet &&
                kind != NetworkInterfaceType.FastEthernetFx &&
                kind != NetworkInterfaceType.FastEthernetT) continue;

            Guid guid;
            var row = new IfRow();
            if (!Guid.TryParse(nic.Id, out guid) ||
                ConvertInterfaceGuidToLuid(ref guid, out row.Luid) != 0 ||
                GetIfEntry2(ref row) != 0) continue;
            if ((row.Flags & (Hardware | Filter | NotConnected | Endpoint)) != Hardware ||
                row.PhysicalMedium == Bluetooth) continue;

            if (wifi)
            {
                if (!checkedStations)
                {
                    stations = ConnectedStations();
                    checkedStations = true;
                }
                // A stopped WLAN service can leave a zero-speed auxiliary port up.
                if (stations != null ? !stations.Contains(guid) : nic.Speed <= 0) continue;
            }
            result.Add(nic);
        }
        return result;
    }
}
