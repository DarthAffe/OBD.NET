using System;
using System.Diagnostics.CodeAnalysis;
using System.Net.NetworkInformation;

namespace OBD.NET.Bluetooth;

/// <summary>
/// Converts the address of a Bluetooth device between its text and the number the systems use.
/// </summary>
internal static class BluetoothAddress
{
    #region Constants

    private const int Length = 6;

    #endregion

    #region Methods

    public static bool TryParse([NotNullWhen(true)] string? text, out ulong address)
    {
        address = 0;
        if (string.IsNullOrWhiteSpace(text) || !PhysicalAddress.TryParse(text, out PhysicalAddress? parsed) || (parsed.GetAddressBytes() is not { Length: Length } bytes))
            return false;

        foreach (byte part in bytes)
            address = (address << 8) | part;

        return true;
    }

    /// <summary>
    /// Writes the address in the usual way, for example <c>00:04:3E:12:34:56</c>.
    /// </summary>
    public static string Format(ulong address)
    {
        Span<byte> bytes = stackalloc byte[Length];
        for (int i = Length - 1; i >= 0; i--)
        {
            bytes[i] = (byte)address;
            address >>= 8;
        }

        return BitConverter.ToString(bytes.ToArray()).Replace('-', ':');
    }

    #endregion
}