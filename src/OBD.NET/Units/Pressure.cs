using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a pressure.
/// </summary>
public readonly record struct Pressure : IComparable<Pressure>, IFormattable
{
    #region Constants

    private const double PascalsPerKilopascal = 1000;
    private const double KilopascalsPerBar = 100;
    private const double KilopascalsPerPoundPerSquareInch = 6.894757293168361;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the pressure in kilopascals (kPa).
    /// </summary>
    public double Kilopascals { get; }

    /// <summary>
    /// Gets the pressure in pascals (Pa).
    /// </summary>
    public double Pascals => Kilopascals * PascalsPerKilopascal;

    /// <summary>
    /// Gets the pressure in bar.
    /// </summary>
    public double Bar => Kilopascals / KilopascalsPerBar;

    /// <summary>
    /// Gets the pressure in pounds per square inch (psi).
    /// </summary>
    public double PoundsPerSquareInch => Kilopascals / KilopascalsPerPoundPerSquareInch;

    #endregion

    #region Constructors

    private Pressure(double kilopascals)
    {
        this.Kilopascals = kilopascals;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a pressure from a value in kilopascals (kPa).
    /// </summary>
    /// <param name="value">The pressure in kilopascals.</param>
    /// <returns>The pressure.</returns>
    public static Pressure FromKilopascals(double value) => new(value);

    /// <summary>
    /// Creates a pressure from a value in pascals (Pa).
    /// </summary>
    /// <param name="value">The pressure in pascals.</param>
    /// <returns>The pressure.</returns>
    public static Pressure FromPascals(double value) => new(value / PascalsPerKilopascal);

    /// <summary>
    /// Creates a pressure from a value in bar.
    /// </summary>
    /// <param name="value">The pressure in bar.</param>
    /// <returns>The pressure.</returns>
    public static Pressure FromBar(double value) => new(value * KilopascalsPerBar);

    /// <summary>
    /// Creates a pressure from a value in pounds per square inch (psi).
    /// </summary>
    /// <param name="value">The pressure in pounds per square inch.</param>
    /// <returns>The pressure.</returns>
    public static Pressure FromPoundsPerSquareInch(double value) => new(value * KilopascalsPerPoundPerSquareInch);

    /// <inheritdoc />
    public int CompareTo(Pressure other) => Kilopascals.CompareTo(other.Kilopascals);

    /// <summary>
    /// Returns the pressure in kilopascals as text, for example <c>101.3 kPa</c>.
    /// </summary>
    /// <returns>The pressure as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the pressure in kilopascals as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The pressure as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Kilopascals, "kPa", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first pressure is lower than the second one.
    /// </summary>
    public static bool operator <(Pressure left, Pressure right) => left.Kilopascals < right.Kilopascals;

    /// <summary>
    /// Checks if the first pressure is higher than the second one.
    /// </summary>
    public static bool operator >(Pressure left, Pressure right) => left.Kilopascals > right.Kilopascals;

    /// <summary>
    /// Checks if the first pressure is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Pressure left, Pressure right) => left.Kilopascals <= right.Kilopascals;

    /// <summary>
    /// Checks if the first pressure is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Pressure left, Pressure right) => left.Kilopascals >= right.Kilopascals;

    #endregion
}