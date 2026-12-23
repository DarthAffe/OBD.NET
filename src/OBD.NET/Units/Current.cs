using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a current.
/// </summary>
public readonly record struct Current : IComparable<Current>, IFormattable
{
    #region Constants

    private const double MilliamperesPerAmpere = 1000;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the current in milliamperes (mA).
    /// </summary>
    public double Milliamperes { get; }

    /// <summary>
    /// Gets the current in amperes (A).
    /// </summary>
    public double Amperes => Milliamperes / MilliamperesPerAmpere;

    #endregion

    #region Constructors

    private Current(double milliamperes)
    {
        this.Milliamperes = milliamperes;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a current from a value in milliamperes (mA).
    /// </summary>
    /// <param name="value">The current in milliamperes.</param>
    /// <returns>The current.</returns>
    public static Current FromMilliamperes(double value) => new(value);

    /// <summary>
    /// Creates a current from a value in amperes (A).
    /// </summary>
    /// <param name="value">The current in amperes.</param>
    /// <returns>The current.</returns>
    public static Current FromAmperes(double value) => new(value * MilliamperesPerAmpere);

    /// <inheritdoc />
    public int CompareTo(Current other) => Milliamperes.CompareTo(other.Milliamperes);

    /// <summary>
    /// Returns the current in milliamperes as text, for example <c>0.5 mA</c>.
    /// </summary>
    /// <returns>The current as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the current in milliamperes as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The current as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Milliamperes, "mA", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first current is lower than the second one.
    /// </summary>
    public static bool operator <(Current left, Current right) => left.Milliamperes < right.Milliamperes;

    /// <summary>
    /// Checks if the first current is higher than the second one.
    /// </summary>
    public static bool operator >(Current left, Current right) => left.Milliamperes > right.Milliamperes;

    /// <summary>
    /// Checks if the first current is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Current left, Current right) => left.Milliamperes <= right.Milliamperes;

    /// <summary>
    /// Checks if the first current is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Current left, Current right) => left.Milliamperes >= right.Milliamperes;

    #endregion
}