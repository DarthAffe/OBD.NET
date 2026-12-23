using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a distance.
/// </summary>
public readonly record struct Distance : IComparable<Distance>, IFormattable
{
    #region Constants

    private const double MetersPerKilometer = 1000;
    private const double KilometersPerMile = 1.609344;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the distance in kilometers (km).
    /// </summary>
    public double Kilometers { get; }

    /// <summary>
    /// Gets the distance in meters (m).
    /// </summary>
    public double Meters => Kilometers * MetersPerKilometer;

    /// <summary>
    /// Gets the distance in miles (mi).
    /// </summary>
    public double Miles => Kilometers / KilometersPerMile;

    #endregion

    #region Constructors

    private Distance(double kilometers)
    {
        this.Kilometers = kilometers;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a distance from a value in kilometers (km).
    /// </summary>
    /// <param name="value">The distance in kilometers.</param>
    /// <returns>The distance.</returns>
    public static Distance FromKilometers(double value) => new(value);

    /// <summary>
    /// Creates a distance from a value in meters (m).
    /// </summary>
    /// <param name="value">The distance in meters.</param>
    /// <returns>The distance.</returns>
    public static Distance FromMeters(double value) => new(value / MetersPerKilometer);

    /// <summary>
    /// Creates a distance from a value in miles (mi).
    /// </summary>
    /// <param name="value">The distance in miles.</param>
    /// <returns>The distance.</returns>
    public static Distance FromMiles(double value) => new(value * KilometersPerMile);

    /// <inheritdoc />
    public int CompareTo(Distance other) => Kilometers.CompareTo(other.Kilometers);

    /// <summary>
    /// Returns the distance in kilometers as text, for example <c>120 km</c>.
    /// </summary>
    /// <returns>The distance as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the distance in kilometers as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The distance as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Kilometers, "km", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first distance is shorter than the second one.
    /// </summary>
    public static bool operator <(Distance left, Distance right) => left.Kilometers < right.Kilometers;

    /// <summary>
    /// Checks if the first distance is longer than the second one.
    /// </summary>
    public static bool operator >(Distance left, Distance right) => left.Kilometers > right.Kilometers;

    /// <summary>
    /// Checks if the first distance is shorter than or equal to the second one.
    /// </summary>
    public static bool operator <=(Distance left, Distance right) => left.Kilometers <= right.Kilometers;

    /// <summary>
    /// Checks if the first distance is longer than or equal to the second one.
    /// </summary>
    public static bool operator >=(Distance left, Distance right) => left.Kilometers >= right.Kilometers;

    #endregion
}