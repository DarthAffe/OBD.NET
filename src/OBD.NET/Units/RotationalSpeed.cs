using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a rotational speed.
/// </summary>
public readonly record struct RotationalSpeed : IComparable<RotationalSpeed>, IFormattable
{
    #region Constants

    private const double RadiansPerSecondPerRevolutionPerMinute = Math.Tau / 60;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the rotational speed in revolutions per minute (rpm).
    /// </summary>
    public double RevolutionsPerMinute { get; }

    /// <summary>
    /// Gets the rotational speed in radians per second (rad/s).
    /// </summary>
    public double RadiansPerSecond => RevolutionsPerMinute * RadiansPerSecondPerRevolutionPerMinute;

    #endregion

    #region Constructors

    private RotationalSpeed(double revolutionsPerMinute)
    {
        this.RevolutionsPerMinute = revolutionsPerMinute;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a rotational speed from a value in revolutions per minute (rpm).
    /// </summary>
    /// <param name="value">The rotational speed in revolutions per minute.</param>
    /// <returns>The rotational speed.</returns>
    public static RotationalSpeed FromRevolutionsPerMinute(double value) => new(value);

    /// <summary>
    /// Creates a rotational speed from a value in radians per second (rad/s).
    /// </summary>
    /// <param name="value">The rotational speed in radians per second.</param>
    /// <returns>The rotational speed.</returns>
    public static RotationalSpeed FromRadiansPerSecond(double value) => new(value / RadiansPerSecondPerRevolutionPerMinute);

    /// <inheritdoc />
    public int CompareTo(RotationalSpeed other) => RevolutionsPerMinute.CompareTo(other.RevolutionsPerMinute);

    /// <summary>
    /// Returns the rotational speed in revolutions per minute as text, for example <c>3000 rpm</c>.
    /// </summary>
    /// <returns>The rotational speed as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the rotational speed in revolutions per minute as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The rotational speed as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(RevolutionsPerMinute, "rpm", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first rotational speed is lower than the second one.
    /// </summary>
    public static bool operator <(RotationalSpeed left, RotationalSpeed right) => left.RevolutionsPerMinute < right.RevolutionsPerMinute;

    /// <summary>
    /// Checks if the first rotational speed is higher than the second one.
    /// </summary>
    public static bool operator >(RotationalSpeed left, RotationalSpeed right) => left.RevolutionsPerMinute > right.RevolutionsPerMinute;

    /// <summary>
    /// Checks if the first rotational speed is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(RotationalSpeed left, RotationalSpeed right) => left.RevolutionsPerMinute <= right.RevolutionsPerMinute;

    /// <summary>
    /// Checks if the first rotational speed is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(RotationalSpeed left, RotationalSpeed right) => left.RevolutionsPerMinute >= right.RevolutionsPerMinute;

    #endregion
}