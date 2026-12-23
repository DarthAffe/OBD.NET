using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents an angle.
/// </summary>
public readonly record struct Angle : IComparable<Angle>, IFormattable
{
    #region Constants

    private const double RadiansPerDegree = Math.PI / 180;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the angle in degrees (°).
    /// </summary>
    public double Degrees { get; }

    /// <summary>
    /// Gets the angle in radians (rad).
    /// </summary>
    public double Radians => Degrees * RadiansPerDegree;

    #endregion

    #region Constructors

    private Angle(double degrees)
    {
        this.Degrees = degrees;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates an angle from a value in degrees (°).
    /// </summary>
    /// <param name="value">The angle in degrees.</param>
    /// <returns>The angle.</returns>
    public static Angle FromDegrees(double value) => new(value);

    /// <summary>
    /// Creates an angle from a value in radians (rad).
    /// </summary>
    /// <param name="value">The angle in radians.</param>
    /// <returns>The angle.</returns>
    public static Angle FromRadians(double value) => new(value / RadiansPerDegree);

    /// <inheritdoc />
    public int CompareTo(Angle other) => Degrees.CompareTo(other.Degrees);

    /// <summary>
    /// Returns the angle in degrees as text, for example <c>12.5°</c>.
    /// </summary>
    /// <returns>The angle as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the angle in degrees as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The angle as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Degrees, "°", format, formatProvider, separator: "");

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first angle is smaller than the second one.
    /// </summary>
    public static bool operator <(Angle left, Angle right) => left.Degrees < right.Degrees;

    /// <summary>
    /// Checks if the first angle is larger than the second one.
    /// </summary>
    public static bool operator >(Angle left, Angle right) => left.Degrees > right.Degrees;

    /// <summary>
    /// Checks if the first angle is smaller than or equal to the second one.
    /// </summary>
    public static bool operator <=(Angle left, Angle right) => left.Degrees <= right.Degrees;

    /// <summary>
    /// Checks if the first angle is larger than or equal to the second one.
    /// </summary>
    public static bool operator >=(Angle left, Angle right) => left.Degrees >= right.Degrees;

    #endregion
}