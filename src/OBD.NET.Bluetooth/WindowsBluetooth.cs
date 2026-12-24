using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Uses the classic Bluetooth of Windows.
/// </summary>
internal static partial class WindowsBluetooth
{
    #region Methods

    [SupportedOSPlatform("windows")]
    public static Stream Connect(ulong address, TimeSpan timeout)
        => Connect(new Socket(RfcommEndPoint.Family, SocketType.Stream, RfcommEndPoint.Protocol), new RfcommEndPoint(address), timeout);

    /// <summary>
    /// Connects the socket. The returned stream owns it, and it is closed if this fails.
    /// </summary>
    public static NetworkStream Connect(Socket socket, EndPoint endPoint, TimeSpan timeout)
    {
        using CancellationTokenSource cancellation = new(timeout);
        try
        {
            // Closing the socket is the only way to end a blocking attempt.
            using (cancellation.Token.Register(socket.Dispose))
                socket.Connect(endPoint);

            return new NetworkStream(socket, true);
        }
        catch
        {
            socket.Dispose();
            if (cancellation.IsCancellationRequested)
                throw new SocketException((int)SocketError.TimedOut);

            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    public static IReadOnlyList<BluetoothConnection> GetPairedDevices()
    {
        List<BluetoothConnection> devices = [];

        SearchParameters parameters = new() { Size = Marshal.SizeOf<SearchParameters>(), ReturnAuthenticated = 1 };
        DeviceInformation device = new() { Size = Marshal.SizeOf<DeviceInformation>() };

        nint search;
        try
        {
            search = BluetoothFindFirstDevice(in parameters, ref device);
        }
        catch (DllNotFoundException)
        {
            // Windows Server can lack Bluetooth completely.
            return devices;
        }

        // Windows doesn't tell reliably why there is no result: with Bluetooth turned off, the error is only "invalid handle".
        if (search == 0)
            return devices;

        try
        {
            do
                devices.Add(ToConnection(in device));
            while (BluetoothFindNextDevice(search, ref device) != 0);
        }
        finally
        {
            _ = BluetoothFindDeviceClose(search);
        }

        return devices;
    }

    internal static BluetoothConnection ToConnection(in DeviceInformation device)
    {
        ReadOnlySpan<char> name = MemoryMarshal.Cast<ushort, char>((ReadOnlySpan<ushort>)device.Name);
        int end = name.IndexOf('\0');
        return new BluetoothConnection($"{device.Address:X12}", new string(end < 0 ? name : name[..end]));
    }

    [LibraryImport("bthprops.cpl")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint BluetoothFindFirstDevice(in SearchParameters parameters, ref DeviceInformation device);

    [LibraryImport("bthprops.cpl")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int BluetoothFindNextDevice(nint search, ref DeviceInformation device);

    [LibraryImport("bthprops.cpl")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int BluetoothFindDeviceClose(nint search);

    #endregion

    #region Data

    /// <summary>
    /// BLUETOOTH_DEVICE_SEARCH_PARAMS
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SearchParameters
    {
        public int Size;
        public int ReturnAuthenticated;
        public int ReturnRemembered;
        public int ReturnUnknown;
        public int ReturnConnected;
        public int IssueInquiry;
        public byte TimeoutMultiplier;
        public nint Radio;
    }

    /// <summary>
    /// BLUETOOTH_DEVICE_INFO
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DeviceInformation
    {
        public int Size;
        public ulong Address;
        public uint DeviceClass;
        public int IsConnected;
        public int IsRemembered;
        public int IsAuthenticated;
        public SystemTime LastSeen;
        public SystemTime LastUsed;
        public DeviceName Name;
    }

    /// <summary>
    /// SYSTEMTIME
    /// </summary>
    [InlineArray(8)]
    internal struct SystemTime
    {
        private ushort _first;
    }

    /// <summary>
    /// The characters of the name. It ends with a 0 if it is shorter.
    /// </summary>
    [InlineArray(248)]
    internal struct DeviceName
    {
        private ushort _first;
    }

    #endregion
}