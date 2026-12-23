using System;
using System.Linq;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// Calculates the checksums of the protocols that are older than CAN.
/// </summary>
internal static class MessageChecksum
{
    #region Methods

    public static string Add(string message, bool isJ1850)
    {
        byte[] bytes = Convert.FromHexString(message.Replace(" ", string.Empty));
        int checksum = isJ1850 ? 0xFF : bytes.Sum(x => x) & 0xFF;
        if (isJ1850)
        {
            // Works bit by bit, to be independent of the implementation in the library.
            foreach (bool bit in bytes.SelectMany(x => Enumerable.Range(0, 8).Select(i => ((x >> (7 - i)) & 1) != 0)))
                checksum = ((checksum << 1) & 0xFF) ^ (((checksum & 0x80) != 0) != bit ? 0x1D : 0);

            checksum ^= 0xFF;
        }

        return $"{message} {checksum:X2}";
    }

    #endregion
}