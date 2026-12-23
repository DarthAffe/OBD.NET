using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a volume flow.
/// </summary>
public readonly record struct VolumeFlow : IComparable<VolumeFlow>, IFormattable
{
    #region Constants

    private const double LitersPerGallon = 3.785411784;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the volume flow in liters per hour (L/h).
    /// </summary>
    public double LitersPerHour { get; }

    /// <summary>
    /// Gets the volume flow in US gallons per hour (gal/h).
    /// </summary>
    public double GallonsPerHour => LitersPerHour / LitersPerGallon;

    #endregion

    #region Constructors

    private VolumeFlow(double litersPerHour)
    {
        this.LitersPerHour = litersPerHour;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a volume flow from a value in liters per hour (L/h).
    /// </summary>
    /// <param name="value">The volume flow in liters per hour.</param>
    /// <returns>The volume flow.</returns>
    public static VolumeFlow FromLitersPerHour(double value) => new(value);

    /// <summary>
    /// Creates a volume flow from a value in US gallons per hour (gal/h).
    /// </summary>
    /// <param name="value">The volume flow in US gallons per hour.</param>
    /// <returns>The volume flow.</returns>
    public static VolumeFlow FromGallonsPerHour(double value) => new(value * LitersPerGallon);

    /// <inheritdoc />
    public int CompareTo(VolumeFlow other) => LitersPerHour.CompareTo(other.LitersPerHour);

    /// <summary>
    /// Returns the volume flow in liters per hour as text, for example <c>8.5 L/h</c>.
    /// </summary>
    /// <returns>The volume flow as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the volume flow in liters per hour as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The volume flow as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(LitersPerHour, "L/h", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first volume flow is lower than the second one.
    /// </summary>
    public static bool operator <(VolumeFlow left, VolumeFlow right) => left.LitersPerHour < right.LitersPerHour;

    /// <summary>
    /// Checks if the first volume flow is higher than the second one.
    /// </summary>
    public static bool operator >(VolumeFlow left, VolumeFlow right) => left.LitersPerHour > right.LitersPerHour;

    /// <summary>
    /// Checks if the first volume flow is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(VolumeFlow left, VolumeFlow right) => left.LitersPerHour <= right.LitersPerHour;

    /// <summary>
    /// Checks if the first volume flow is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(VolumeFlow left, VolumeFlow right) => left.LitersPerHour >= right.LitersPerHour;

    #endregion
}