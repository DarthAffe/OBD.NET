using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a torque.
/// </summary>
public readonly record struct Torque : IComparable<Torque>, IFormattable
{
    #region Constants

    private const double NewtonMetersPerPoundFoot = 1.3558179483314004;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the torque in newton meters (Nm).
    /// </summary>
    public double NewtonMeters { get; }

    /// <summary>
    /// Gets the torque in pound-feet (lb-ft).
    /// </summary>
    public double PoundFeet => NewtonMeters / NewtonMetersPerPoundFoot;

    #endregion

    #region Constructors

    private Torque(double newtonMeters)
    {
        this.NewtonMeters = newtonMeters;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a torque from a value in newton meters (Nm).
    /// </summary>
    /// <param name="value">The torque in newton meters.</param>
    /// <returns>The torque.</returns>
    public static Torque FromNewtonMeters(double value) => new(value);

    /// <summary>
    /// Creates a torque from a value in pound-feet (lb-ft).
    /// </summary>
    /// <param name="value">The torque in pound-feet.</param>
    /// <returns>The torque.</returns>
    public static Torque FromPoundFeet(double value) => new(value * NewtonMetersPerPoundFoot);

    /// <inheritdoc />
    public int CompareTo(Torque other) => NewtonMeters.CompareTo(other.NewtonMeters);

    /// <summary>
    /// Returns the torque in newton meters as text, for example <c>400 Nm</c>.
    /// </summary>
    /// <returns>The torque as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the torque in newton meters as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The torque as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(NewtonMeters, "Nm", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first torque is lower than the second one.
    /// </summary>
    public static bool operator <(Torque left, Torque right) => left.NewtonMeters < right.NewtonMeters;

    /// <summary>
    /// Checks if the first torque is higher than the second one.
    /// </summary>
    public static bool operator >(Torque left, Torque right) => left.NewtonMeters > right.NewtonMeters;

    /// <summary>
    /// Checks if the first torque is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Torque left, Torque right) => left.NewtonMeters <= right.NewtonMeters;

    /// <summary>
    /// Checks if the first torque is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Torque left, Torque right) => left.NewtonMeters >= right.NewtonMeters;

    #endregion
}