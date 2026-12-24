using System.Collections.Generic;

namespace OBD.NET.Protocol;

/// <summary>
/// The state of an app that listens to the CAN bus, and the commands that are needed for it.
/// </summary>
/// <param name="filters">The messages the app is interested in, or <c>null</c> for all.</param>
internal sealed class CanListening(CanFilter[]? filters)
{
    #region Constants

    private const uint StandardIdMask = 0x7FF;

    /// <summary>
    /// The command that makes the adapter pass on everything until it is interrupted.
    /// </summary>
    public const string MonitorCommand = "ATMA";

    /// <summary>
    /// Keeps the adapter from confirming messages, which would already influence the bus. This is the default, but it can be changed permanently.
    /// Adapters that don't know the command are always silent.
    /// </summary>
    public const string SilentCommand = "ATCSM1";

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets or sets the lines of the current round, or <c>null</c> if the adapter is not listening.
    /// </summary>
    public LineQueue? Lines { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the adapter has all settings.
    /// </summary>
    public bool IsConfigured { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether messages were lost since the last one the app has received.
    /// </summary>
    public bool HasGap { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current round had any messages, including those that were filtered out.
    /// </summary>
    public bool HasMessages { get; set; }

    /// <summary>
    /// Gets or sets how many rounds in a row have ended without a message.
    /// </summary>
    public int EmptyRoundCount { get; set; }

    /// <summary>
    /// Gets or sets the last problem of the current round. It is the reason if the adapter stops.
    /// </summary>
    public ObdError? Error { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Returns whether the app is interested in messages with the given ID.
    /// </summary>
    public bool Accepts(uint id)
    {
        if (filters == null)
            return true;

        foreach (CanFilter filter in filters)
            if (filter.Matches(id))
                return true;

        return false;
    }

    /// <summary>
    /// Returns the commands that select the protocol and the messages.
    /// </summary>
    /// <remarks>
    /// The adapter only has a single filter, so it can let more messages pass than wanted. It is set even if all messages are wanted, because by default some adapters only pass on answers to OBD requests.
    /// </remarks>
    public IReadOnlyList<string> GetCommands(ObdProtocol protocol)
    {
        uint id = 0;
        uint mask = 0;
        if (filters != null)
        {
            id = filters[0].Id;
            mask = filters[0].Mask;
            foreach (CanFilter filter in filters)
                mask &= filter.Mask & ~(filter.Id ^ id);
        }

        // The format of the numbers has to fit the usual IDs of the car, but messages with the other one could be there too.
        id &= mask;
        bool isStandard = (protocol is ObdProtocol.Can11Bit500K or ObdProtocol.Can11Bit250K) && (id <= StandardIdMask);
        string idText = isStandard ? $"{id:X3}" : $"{id:X8}";
        string maskText = isStandard ? $"{mask & StandardIdMask:X3}" : $"{mask:X8}";

        // With the automatic protocol the adapter would search for another one if the bus is quiet, and it also resets the filter.
        // Without auto formatting the messages are passed on unchanged.
        return [$"ATTP{(int)protocol:X}", "ATCAF0", $"ATCM{maskText}", $"ATCF{idText}"];
    }

    /// <summary>
    /// Returns the commands that make normal requests possible again. The protocol has to be the last one, because it can also restore the filter.
    /// </summary>
    public static IReadOnlyList<string> GetResetCommands(ObdProtocol protocol) => ["ATCAF1", "ATCRA", $"ATTP{(int)protocol:X}"];

    #endregion
}