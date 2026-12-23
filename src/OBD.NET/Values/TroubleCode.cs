namespace OBD.NET.Values;

/// <summary>
/// Represents a diagnostic trouble code (DTC), for example P0133. The library contains no descriptions of the codes.
/// </summary>
/// <param name="RawValue">The two bytes sent by the car, for example 0x0133 for P0133 and 0xC158 for U0158.</param>
public readonly record struct TroubleCode(ushort RawValue)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the part of the car the code belongs to.
    /// </summary>
    public TroubleCodeCategory Category => (TroubleCodeCategory)(RawValue >> 14);

    #endregion

    #region Methods

    /// <summary>
    /// Returns the code as it is usually written.
    /// </summary>
    /// <returns>A letter and four digits, for example P0133.</returns>
    public override string ToString() => $"{"PCBU"[RawValue >> 14]}{RawValue & 0x3FFF:X4}";

    #endregion
}