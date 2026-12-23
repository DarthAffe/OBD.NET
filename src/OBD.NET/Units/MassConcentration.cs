using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a mass concentration.
/// </summary>
public readonly record struct MassConcentration : IComparable<MassConcentration>, IFormattable
{
    #region Properties & Fields

    /// <summary>
    /// Gets the mass concentration in milligrams per cubic meter (mg/m³).
    /// </summary>
    public double MilligramsPerCubicMeter { get; }

    #endregion

    #region Constructors

    private MassConcentration(double milligramsPerCubicMeter)
    {
        this.MilligramsPerCubicMeter = milligramsPerCubicMeter;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a mass concentration from a value in milligrams per cubic meter (mg/m³).
    /// </summary>
    /// <param name="value">The mass concentration in milligrams per cubic meter.</param>
    /// <returns>The mass concentration.</returns>
    public static MassConcentration FromMilligramsPerCubicMeter(double value) => new(value);

    /// <inheritdoc />
    public int CompareTo(MassConcentration other) => MilligramsPerCubicMeter.CompareTo(other.MilligramsPerCubicMeter);

    /// <summary>
    /// Returns the mass concentration in milligrams per cubic meter as text, for example <c>1.25 mg/m³</c>.
    /// </summary>
    /// <returns>The mass concentration as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the mass concentration in milligrams per cubic meter as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The mass concentration as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(MilligramsPerCubicMeter, "mg/m³", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first mass concentration is lower than the second one.
    /// </summary>
    public static bool operator <(MassConcentration left, MassConcentration right) => left.MilligramsPerCubicMeter < right.MilligramsPerCubicMeter;

    /// <summary>
    /// Checks if the first mass concentration is higher than the second one.
    /// </summary>
    public static bool operator >(MassConcentration left, MassConcentration right) => left.MilligramsPerCubicMeter > right.MilligramsPerCubicMeter;

    /// <summary>
    /// Checks if the first mass concentration is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(MassConcentration left, MassConcentration right) => left.MilligramsPerCubicMeter <= right.MilligramsPerCubicMeter;

    /// <summary>
    /// Checks if the first mass concentration is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(MassConcentration left, MassConcentration right) => left.MilligramsPerCubicMeter >= right.MilligramsPerCubicMeter;

    #endregion
}