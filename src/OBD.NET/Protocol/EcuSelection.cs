using System;
using System.Collections.Generic;
using OBD.NET.Commands;

namespace OBD.NET.Protocol;

/// <summary>
/// The commands that tell the adapter which ECU to talk to.
/// </summary>
internal static class EcuSelection
{
    #region Constants

    /// <summary>
    /// The commands that make the adapter accept the answers defined for OBD again. They are only needed after an address with <see cref="EcuAddress.NeedsFilter"/>.
    /// </summary>
    public static readonly IReadOnlyList<string> ResetCommands = ["ATCRA", "ATFCSM0"];

    #endregion

    #region Methods

    /// <summary>
    /// Returns the commands to select an ECU.
    /// </summary>
    /// <param name="protocol">The protocol of the car.</param>
    /// <param name="target">The ECU, or <c>null</c> to reach all that are responsible for emissions.</param>
    public static IReadOnlyList<string> GetCommands(ObdProtocol protocol, EcuAddress? target)
    {
        if (target == null)
            return [$"ATSH{GetFunctionalHeader(protocol)}"];

        switch (protocol)
        {
            case ObdProtocol.Can11Bit500K or ObdProtocol.Can11Bit250K when target.NeedsFilter:
                // An ECU only sends the rest of a long answer after it was told to continue. The adapter does this by itself, but only knows where to if the ID is defined for OBD.
                string request = $"{target.RequestId:X3}";
                return [$"ATSH{request}", $"ATCRA{target.ResponseId:X3}", $"ATFCSH{request}", "ATFCSD300000", "ATFCSM1"];

            case ObdProtocol.Can11Bit500K or ObdProtocol.Can11Bit250K:
                return [$"ATSH{target.RequestId:X3}"];

            case ObdProtocol.Can29Bit500K or ObdProtocol.Can29Bit250K:
                // The adapter adds the first byte, which is always 18.
                return [$"ATSH{target.RequestId & 0xFFFFFF:X6}"];

            default:
                // OBD messages are limited to seven bytes, but others can be longer.
                return [$"ATSH{target.RequestId:X6}", "ATAL"];
        }
    }

    private static string GetFunctionalHeader(ObdProtocol protocol) => protocol switch
    {
        ObdProtocol.Can11Bit500K or ObdProtocol.Can11Bit250K => "7DF",
        ObdProtocol.Can29Bit500K or ObdProtocol.Can29Bit250K => "DB33F1",
        ObdProtocol.J1850Pwm => "616AF1",
        ObdProtocol.J1850Vpw => "686AF1",
        ObdProtocol.KwpSlowInit or ObdProtocol.KwpFastInit => "C233F1",
        _ => throw new ArgumentOutOfRangeException(nameof(protocol), protocol, "The protocol can't address a single ECU.")
    };

    #endregion
}