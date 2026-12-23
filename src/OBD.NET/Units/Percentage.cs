using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a percentage.
/// </summary>
public readonly record struct Percentage : IComparable<Percentage>, IFormattable
{
    #region Constants

    private const double PercentPerWhole = 100;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the percentage in percent (%).
    /// </summary>
    public double Percent { get; }

    /// <summary>
    /// Gets the percentage as a fraction (1 = 100 %).
    /// </summary>
    public double Fraction => Percent / PercentPerWhole;

    #endregion

    #region Constructors

    private Percentage(double percent)
    {
        this.Percent = percent;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a percentage from a value in percent (%).
    /// </summary>
    /// <param name="value">The percentage in percent.</param>
    /// <returns>The percentage.</returns>
    public static Percentage FromPercent(double value) => new(value);

    /// <summary>
    /// Creates a percentage from a fraction (1 = 100 %).
    /// </summary>
    /// <param name="value">The percentage as a fraction.</param>
    /// <returns>The percentage.</returns>
    public static Percentage FromFraction(double value) => new(value * PercentPerWhole);

    /// <inheritdoc />
    public int CompareTo(Percentage other) => Percent.CompareTo(other.Percent);

    /// <summary>
    /// Returns the percentage in percent as text, for example <c>39.2 %</c>.
    /// </summary>
    /// <returns>The percentage as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the percentage in percent as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The percentage as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Percent, "%", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first percentage is lower than the second one.
    /// </summary>
    public static bool operator <(Percentage left, Percentage right) => left.Percent < right.Percent;

    /// <summary>
    /// Checks if the first percentage is higher than the second one.
    /// </summary>
    public static bool operator >(Percentage left, Percentage right) => left.Percent > right.Percent;

    /// <summary>
    /// Checks if the first percentage is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Percentage left, Percentage right) => left.Percent <= right.Percent;

    /// <summary>
    /// Checks if the first percentage is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Percentage left, Percentage right) => left.Percent >= right.Percent;

    #endregion
}