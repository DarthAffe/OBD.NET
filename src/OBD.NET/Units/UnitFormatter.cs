using System;

namespace OBD.NET.Units;

/// <summary>
/// Contains the formatting shared by all units.
/// </summary>
internal static class UnitFormatter
{
    #region Constants

    private const string DefaultFormat = "0.##";

    #endregion

    #region Methods

    public static string Format(double value, string symbol, string? format, IFormatProvider? formatProvider)
        => $"{value.ToString(string.IsNullOrEmpty(format) ? DefaultFormat : format, formatProvider)} {symbol}";

    #endregion
}