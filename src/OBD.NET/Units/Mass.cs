using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a mass.
/// </summary>
public readonly record struct Mass : IComparable<Mass>, IFormattable
{
    #region Constants

    private const double MilligramsPerGram = 1000;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the mass in milligrams (mg).
    /// </summary>
    public double Milligrams { get; }

    /// <summary>
    /// Gets the mass in grams (g).
    /// </summary>
    public double Grams => Milligrams / MilligramsPerGram;

    #endregion

    #region Constructors

    private Mass(double milligrams)
    {
        this.Milligrams = milligrams;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a mass from a value in milligrams (mg).
    /// </summary>
    /// <param name="value">The mass in milligrams.</param>
    /// <returns>The mass.</returns>
    public static Mass FromMilligrams(double value) => new(value);

    /// <summary>
    /// Creates a mass from a value in grams (g).
    /// </summary>
    /// <param name="value">The mass in grams.</param>
    /// <returns>The mass.</returns>
    public static Mass FromGrams(double value) => new(value * MilligramsPerGram);

    /// <inheritdoc />
    public int CompareTo(Mass other) => Milligrams.CompareTo(other.Milligrams);

    /// <summary>
    /// Returns the mass in milligrams as text, for example <c>0.5 mg</c>.
    /// </summary>
    /// <returns>The mass as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the mass in milligrams as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The mass as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Milligrams, "mg", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first mass is lower than the second one.
    /// </summary>
    public static bool operator <(Mass left, Mass right) => left.Milligrams < right.Milligrams;

    /// <summary>
    /// Checks if the first mass is higher than the second one.
    /// </summary>
    public static bool operator >(Mass left, Mass right) => left.Milligrams > right.Milligrams;

    /// <summary>
    /// Checks if the first mass is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Mass left, Mass right) => left.Milligrams <= right.Milligrams;

    /// <summary>
    /// Checks if the first mass is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Mass left, Mass right) => left.Milligrams >= right.Milligrams;

    #endregion
}