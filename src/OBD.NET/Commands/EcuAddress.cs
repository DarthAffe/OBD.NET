using System;

namespace OBD.NET.Commands;

/// <summary>
/// The address of a single ECU. With it, a command only reaches this ECU instead of all that are responsible for emissions.
/// </summary>
/// <remarks>
/// <para>
/// The addresses depend on the car and its protocol. If a car uses another protocol than the address is made for, the request is not sent and fails with <see cref="ObdError.NoData"/>.
/// ISO 9141-2 can't address a single ECU.
/// </para>
/// <para>
/// Only addresses that are meant for diagnostics are allowed. Everything else could be mistaken for a message of another ECU, for example of the brakes.
/// </para>
/// <list type="table">
/// <listheader><term>Protocol</term><description>Request</description></listheader>
/// <item><term>CAN with 11 bit IDs</term><description>The ID from <c>0x700</c> to <c>0x7FF</c>, for example <c>0x7E0</c> for the engine and usually <c>0x7E1</c> for the transmission.</description></item>
/// <item><term>CAN with 29 bit IDs</term><description><c>0x18DAxxF1</c>, where xx is the address of the ECU.</description></item>
/// <item><term>J1850</term><description>The three header bytes, for example <c>0x6C10F1</c> (VPW) or <c>0xC410F1</c> (PWM). The second one is the address of the ECU.</description></item>
/// <item><term>KWP2000</term><description>The three header bytes, for example <c>0x8210F1</c>. The adapter sets the length in the first one.</description></item>
/// </list>
/// </remarks>
public sealed record EcuAddress
{
    #region Constants

    private const uint TesterAddress = 0xF1;

    private const uint MinimumStandardId = 0x700;
    private const uint MaximumStandardId = 0x7FF;
    private const uint FunctionalStandardId = 0x7DF;
    private const uint FirstObdRequestId = 0x7E0;
    private const uint FirstObdResponseId = 0x7E8;
    private const uint LastObdResponseId = 0x7EF;
    private const uint ObdResponseOffset = FirstObdResponseId - FirstObdRequestId;

    private const uint ExtendedIdPrefix = 0x18DA;
    private const uint MaximumHeader = 0xFFFFFF;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the CAN ID or the three header bytes requests are sent with.
    /// </summary>
    public uint RequestId { get; }

    /// <summary>
    /// Gets the CAN ID or the address the ECU answers with. This is the same as <see cref="Reading{T}.Ecu"/>.
    /// </summary>
    public uint ResponseId { get; }

    private bool HasStandardId => RequestId <= MaximumStandardId;
    private bool HasExtendedId => RequestId > MaximumHeader;

    /// <summary>
    /// Gets a value indicating whether the adapter has to be told which answers to accept. It only knows the IDs that are defined for OBD.
    /// </summary>
    internal bool NeedsFilter => HasStandardId && (GetResponseId(RequestId) != ResponseId);

    #endregion

    #region Constructors

    /// <summary>
    /// Creates the address of an ECU that answers with the ID defined by the standard.
    /// </summary>
    /// <param name="requestId">The CAN ID or the three header bytes requests are sent with. An 11 bit ID has to be in the range from <c>0x7E0</c> to <c>0x7E7</c>.</param>
    /// <exception cref="ArgumentException">The ID is not meant for diagnostics, or it is not defined which ID the ECU answers with.</exception>
    public EcuAddress(uint requestId)
        : this(requestId, GetResponseId(requestId) ?? throw new ArgumentException($"It is not defined with which ID the ECU {requestId:X} answers, so it has to be specified too.", nameof(requestId)))
    { }

    /// <summary>
    /// Creates the address of an ECU. This is needed for 11 bit IDs outside of the range from <c>0x7E0</c> to <c>0x7E7</c>, because each manufacturer has its own rules for them.
    /// </summary>
    /// <param name="requestId">The CAN ID or the three header bytes requests are sent with.</param>
    /// <param name="responseId">The CAN ID or the address the ECU answers with.</param>
    /// <exception cref="ArgumentException">At least one of the IDs is not meant for diagnostics, or they don't belong together.</exception>
    public EcuAddress(uint requestId, uint responseId)
    {
        if (!IsRequestId(requestId))
            throw new ArgumentException($"The ID {requestId:X} is not known to be meant for requests to a single ECU.", nameof(requestId));

        bool isValidResponse = requestId <= MaximumStandardId ? (responseId is >= MinimumStandardId and <= MaximumStandardId and not FunctionalStandardId) && (responseId != requestId)
                                                              : responseId == GetResponseId(requestId);
        if (!isValidResponse)
            throw new ArgumentException($"The ID {responseId:X} can't be the one the ECU {requestId:X} answers with.", nameof(responseId));

        this.RequestId = requestId;
        this.ResponseId = responseId;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Checks if a car with the given protocol can have an ECU with this address.
    /// </summary>
    internal bool IsUsableWith(ObdProtocol protocol) => protocol switch
    {
        ObdProtocol.Can11Bit500K or ObdProtocol.Can11Bit250K => HasStandardId,
        ObdProtocol.Can29Bit500K or ObdProtocol.Can29Bit250K => HasExtendedId,
        ObdProtocol.J1850Pwm or ObdProtocol.J1850Vpw => !HasStandardId && !HasExtendedId && IsJ1850Header(RequestId),
        ObdProtocol.KwpSlowInit or ObdProtocol.KwpFastInit => !HasStandardId && !HasExtendedId && IsKwpHeader(RequestId),
        _ => false
    };

    /// <summary>
    /// Returns the ID or the three header bytes that identify the ECU.
    /// </summary>
    /// <returns>The hexadecimal number.</returns>
    public override string ToString() => $"{RequestId:X}";

    private static bool IsRequestId(uint id)
    {
        if (id <= MaximumStandardId)
            return id is >= MinimumStandardId and not FunctionalStandardId and not (>= FirstObdResponseId and <= LastObdResponseId);

        // The adapter is the sender. It can't ask itself.
        if (((id & 0xFF) != TesterAddress) || (GetReceiver(id) == TesterAddress))
            return false;

        return id > MaximumHeader ? (id >> 16) == ExtendedIdPrefix : IsJ1850Header(id) || IsKwpHeader(id);
    }

    private static uint? GetResponseId(uint requestId) => requestId switch
    {
        >= FirstObdRequestId and < FirstObdResponseId => requestId + ObdResponseOffset,
        <= MaximumStandardId => null,
        <= MaximumHeader => GetReceiver(requestId),
        _ => (ExtendedIdPrefix << 16) | (TesterAddress << 8) | GetReceiver(requestId)
    };

    private static uint GetReceiver(uint id) => (id >> 8) & 0xFF;

    // This bit tells that the second byte is the address of an ECU and not the one of a function, which many could feel responsible for.
    private static bool IsJ1850Header(uint header) => ((header >> 16) & 0b100) != 0;

    // The first two bits mean the same here. The others are the length, but with a second digit of 0 the adapter would use a header with four bytes.
    private static bool IsKwpHeader(uint header) => ((header >> 22) == 0b10) && (((header >> 16) & 0xF) != 0);

    #endregion
}