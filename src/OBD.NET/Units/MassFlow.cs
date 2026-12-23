using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a mass flow.
/// </summary>
public readonly record struct MassFlow : IComparable<MassFlow>, IFormattable
{
    #region Constants

    private const double KilogramsPerHourPerGramPerSecond = 3.6;
    private const double GramsPerSecondPerPoundPerMinute = 453.59237 / 60;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the mass flow in grams per second (g/s).
    /// </summary>
    public double GramsPerSecond { get; }

    /// <summary>
    /// Gets the mass flow in kilograms per hour (kg/h).
    /// </summary>
    public double KilogramsPerHour => GramsPerSecond * KilogramsPerHourPerGramPerSecond;

    /// <summary>
    /// Gets the mass flow in pounds per minute (lb/min).
    /// </summary>
    public double PoundsPerMinute => GramsPerSecond / GramsPerSecondPerPoundPerMinute;

    #endregion

    #region Constructors

    private MassFlow(double gramsPerSecond)
    {
        this.GramsPerSecond = gramsPerSecond;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a mass flow from a value in grams per second (g/s).
    /// </summary>
    /// <param name="value">The mass flow in grams per second.</param>
    /// <returns>The mass flow.</returns>
    public static MassFlow FromGramsPerSecond(double value) => new(value);

    /// <summary>
    /// Creates a mass flow from a value in kilograms per hour (kg/h).
    /// </summary>
    /// <param name="value">The mass flow in kilograms per hour.</param>
    /// <returns>The mass flow.</returns>
    public static MassFlow FromKilogramsPerHour(double value) => new(value / KilogramsPerHourPerGramPerSecond);

    /// <summary>
    /// Creates a mass flow from a value in pounds per minute (lb/min).
    /// </summary>
    /// <param name="value">The mass flow in pounds per minute.</param>
    /// <returns>The mass flow.</returns>
    public static MassFlow FromPoundsPerMinute(double value) => new(value * GramsPerSecondPerPoundPerMinute);

    /// <inheritdoc />
    public int CompareTo(MassFlow other) => GramsPerSecond.CompareTo(other.GramsPerSecond);

    /// <summary>
    /// Returns the mass flow in grams per second as text, for example <c>12.5 g/s</c>.
    /// </summary>
    /// <returns>The mass flow as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the mass flow in grams per second as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The mass flow as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(GramsPerSecond, "g/s", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first mass flow is lower than the second one.
    /// </summary>
    public static bool operator <(MassFlow left, MassFlow right) => left.GramsPerSecond < right.GramsPerSecond;

    /// <summary>
    /// Checks if the first mass flow is higher than the second one.
    /// </summary>
    public static bool operator >(MassFlow left, MassFlow right) => left.GramsPerSecond > right.GramsPerSecond;

    /// <summary>
    /// Checks if the first mass flow is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(MassFlow left, MassFlow right) => left.GramsPerSecond <= right.GramsPerSecond;

    /// <summary>
    /// Checks if the first mass flow is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(MassFlow left, MassFlow right) => left.GramsPerSecond >= right.GramsPerSecond;

    #endregion
}