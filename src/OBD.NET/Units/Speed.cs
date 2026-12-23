using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a speed.
/// </summary>
public readonly record struct Speed : IComparable<Speed>, IFormattable
{
    #region Constants

    private const double KilometersPerMile = 1.609344;
    private const double KilometersPerHourPerMeterPerSecond = 3.6;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the speed in kilometers per hour (km/h).
    /// </summary>
    public double KilometersPerHour { get; }

    /// <summary>
    /// Gets the speed in miles per hour (mph).
    /// </summary>
    public double MilesPerHour => KilometersPerHour / KilometersPerMile;

    /// <summary>
    /// Gets the speed in meters per second (m/s).
    /// </summary>
    public double MetersPerSecond => KilometersPerHour / KilometersPerHourPerMeterPerSecond;

    #endregion

    #region Constructors

    private Speed(double kilometersPerHour)
    {
        this.KilometersPerHour = kilometersPerHour;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a speed from a value in kilometers per hour (km/h).
    /// </summary>
    /// <param name="value">The speed in kilometers per hour.</param>
    /// <returns>The speed.</returns>
    public static Speed FromKilometersPerHour(double value) => new(value);

    /// <summary>
    /// Creates a speed from a value in miles per hour (mph).
    /// </summary>
    /// <param name="value">The speed in miles per hour.</param>
    /// <returns>The speed.</returns>
    public static Speed FromMilesPerHour(double value) => new(value * KilometersPerMile);

    /// <summary>
    /// Creates a speed from a value in meters per second (m/s).
    /// </summary>
    /// <param name="value">The speed in meters per second.</param>
    /// <returns>The speed.</returns>
    public static Speed FromMetersPerSecond(double value) => new(value * KilometersPerHourPerMeterPerSecond);

    /// <inheritdoc />
    public int CompareTo(Speed other) => KilometersPerHour.CompareTo(other.KilometersPerHour);

    /// <summary>
    /// Returns the speed in kilometers per hour as text, for example <c>88 km/h</c>.
    /// </summary>
    /// <returns>The speed as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the speed in kilometers per hour as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The speed as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(KilometersPerHour, "km/h", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first speed is lower than the second one.
    /// </summary>
    public static bool operator <(Speed left, Speed right) => left.KilometersPerHour < right.KilometersPerHour;

    /// <summary>
    /// Checks if the first speed is higher than the second one.
    /// </summary>
    public static bool operator >(Speed left, Speed right) => left.KilometersPerHour > right.KilometersPerHour;

    /// <summary>
    /// Checks if the first speed is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Speed left, Speed right) => left.KilometersPerHour <= right.KilometersPerHour;

    /// <summary>
    /// Checks if the first speed is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Speed left, Speed right) => left.KilometersPerHour >= right.KilometersPerHour;

    #endregion
}