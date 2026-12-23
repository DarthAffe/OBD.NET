namespace OBD.NET;

/// <summary>
/// The protocols a car can use. The numbers are the ones the adapter uses.
/// </summary>
public enum ObdProtocol
{
    /// <summary>
    /// The adapter searches for the protocol.
    /// </summary>
    Automatic = 0,

    /// <summary>
    /// SAE J1850 PWM with 41.6 kbit/s.
    /// </summary>
    J1850Pwm = 1,

    /// <summary>
    /// SAE J1850 VPW with 10.4 kbit/s.
    /// </summary>
    J1850Vpw = 2,

    /// <summary>
    /// ISO 9141-2.
    /// </summary>
    Iso9141 = 3,

    /// <summary>
    /// ISO 14230-4 (KWP2000) with slow initialization.
    /// </summary>
    KwpSlowInit = 4,

    /// <summary>
    /// ISO 14230-4 (KWP2000) with fast initialization.
    /// </summary>
    KwpFastInit = 5,

    /// <summary>
    /// ISO 15765-4 (CAN) with 11 bit IDs and 500 kbit/s.
    /// </summary>
    Can11Bit500K = 6,

    /// <summary>
    /// ISO 15765-4 (CAN) with 29 bit IDs and 500 kbit/s.
    /// </summary>
    Can29Bit500K = 7,

    /// <summary>
    /// ISO 15765-4 (CAN) with 11 bit IDs and 250 kbit/s.
    /// </summary>
    Can11Bit250K = 8,

    /// <summary>
    /// ISO 15765-4 (CAN) with 29 bit IDs and 250 kbit/s.
    /// </summary>
    Can29Bit250K = 9
}