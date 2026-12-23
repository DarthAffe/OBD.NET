using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a voltage.
/// </summary>
public readonly record struct Voltage : IComparable<Voltage>, IFormattable
{
    #region Constants

    private const double MillivoltsPerVolt = 1000;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the voltage in volts (V).
    /// </summary>
    public double Volts { get; }

    /// <summary>
    /// Gets the voltage in millivolts (mV).
    /// </summary>
    public double Millivolts => Volts * MillivoltsPerVolt;

    #endregion

    #region Constructors

    private Voltage(double volts)
    {
        this.Volts = volts;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a voltage from a value in volts (V).
    /// </summary>
    /// <param name="value">The voltage in volts.</param>
    /// <returns>The voltage.</returns>
    public static Voltage FromVolts(double value) => new(value);

    /// <summary>
    /// Creates a voltage from a value in millivolts (mV).
    /// </summary>
    /// <param name="value">The voltage in millivolts.</param>
    /// <returns>The voltage.</returns>
    public static Voltage FromMillivolts(double value) => new(value / MillivoltsPerVolt);

    /// <inheritdoc />
    public int CompareTo(Voltage other) => Volts.CompareTo(other.Volts);

    /// <summary>
    /// Returns the voltage in volts as text, for example <c>14.4 V</c>.
    /// </summary>
    /// <returns>The voltage as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the voltage in volts as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The voltage as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Volts, "V", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first voltage is lower than the second one.
    /// </summary>
    public static bool operator <(Voltage left, Voltage right) => left.Volts < right.Volts;

    /// <summary>
    /// Checks if the first voltage is higher than the second one.
    /// </summary>
    public static bool operator >(Voltage left, Voltage right) => left.Volts > right.Volts;

    /// <summary>
    /// Checks if the first voltage is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Voltage left, Voltage right) => left.Volts <= right.Volts;

    /// <summary>
    /// Checks if the first voltage is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Voltage left, Voltage right) => left.Volts >= right.Volts;

    #endregion
}