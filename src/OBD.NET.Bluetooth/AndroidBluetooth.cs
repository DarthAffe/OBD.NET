using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using Android.Bluetooth;
using Android.Content;
using Java.Util;
using AndroidSocket = Android.Bluetooth.BluetoothSocket;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Uses the classic Bluetooth of Android. This is only part of the build for Android.
/// </summary>
internal static class AndroidBluetooth
{
    #region Constants

    // The id of the serial port service, which is the same for all devices.
    private const string SerialPortService = "00001101-0000-1000-8000-00805F9B34FB";

    #endregion

    #region Methods

    public static Stream Connect(string address, TimeSpan timeout)
    {
        try
        {
            BluetoothAdapter adapter = GetAdapter() ?? throw new SocketException((int)SocketError.AddressFamilyNotSupported, "This device has no Bluetooth.");
            if (!adapter.IsEnabled)
                throw new SocketException((int)SocketError.NetworkDown, "Bluetooth is turned off.");

            AndroidSocket socket = adapter.GetRemoteDevice(address)!.CreateRfcommSocketToServiceRecord(UUID.FromString(SerialPortService))!;
            AndroidStream stream = new(socket.InputStream!, socket.OutputStream!, socket.Close);
            return BluetoothSocket.Run(stream, timeout, () =>
            {
                socket.Connect();
                return stream;
            });
        }
        catch (Java.Lang.SecurityException exception)
        {
            throw CreateAccessDenied(exception);
        }
        catch (Java.IO.IOException exception)
        {
            // Android gives no usable reason.
            throw new SocketException((int)SocketError.HostDown, $"The Bluetooth device can't be reached ({exception.Message}).");
        }
    }

    public static IReadOnlyList<BluetoothConnection> GetPairedDevices()
    {
        try
        {
            List<BluetoothConnection> devices = [];
            foreach (BluetoothDevice device in GetAdapter()?.BondedDevices ?? [])
            {
                // These have no serial port.
                if (device.Type != BluetoothDeviceType.Le)
                    devices.Add(new BluetoothConnection(device.Address!, device.Name));
            }

            return devices;
        }
        catch (Java.Lang.SecurityException exception)
        {
            throw CreateAccessDenied(exception);
        }
    }

    /// <summary>
    /// Gets the Bluetooth of the device, or <see langword="null"/> if it has none. It can be turned off.
    /// </summary>
    internal static BluetoothAdapter? GetAdapter()
        => (Android.App.Application.Context.GetSystemService(Context.BluetoothService) as BluetoothManager)?.Adapter;

    private static SocketException CreateAccessDenied(Java.Lang.SecurityException exception)
        => new((int)SocketError.AccessDenied, $"The app is not allowed to use Bluetooth. It needs the permission BLUETOOTH_CONNECT, or BLUETOOTH on Android 11 and older ({exception.Message}).");

    #endregion
}