using System;

namespace OBD.NET.Units;

/// <summary>
/// Represents a temperature.
/// </summary>
public readonly record struct Temperature : IComparable<Temperature>, IFormattable
{
    #region Constants

    private const double FahrenheitPerCelsius = 1.8;
    private const double FahrenheitOffset = 32;
    private const double KelvinOffset = 273.15;

    #endregion

    #region Properties & Fields

    /// <summary>
    /// Gets the temperature in degrees Celsius (°C).
    /// </summary>
    public double Celsius { get; }

    /// <summary>
    /// Gets the temperature in degrees Fahrenheit (°F).
    /// </summary>
    public double Fahrenheit => (Celsius * FahrenheitPerCelsius) + FahrenheitOffset;

    /// <summary>
    /// Gets the temperature in Kelvin (K).
    /// </summary>
    public double Kelvin => Celsius + KelvinOffset;

    #endregion

    #region Constructors

    private Temperature(double celsius)
    {
        this.Celsius = celsius;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a temperature from a value in degrees Celsius (°C).
    /// </summary>
    /// <param name="value">The temperature in degrees Celsius.</param>
    /// <returns>The temperature.</returns>
    public static Temperature FromCelsius(double value) => new(value);

    /// <summary>
    /// Creates a temperature from a value in degrees Fahrenheit (°F).
    /// </summary>
    /// <param name="value">The temperature in degrees Fahrenheit.</param>
    /// <returns>The temperature.</returns>
    public static Temperature FromFahrenheit(double value) => new((value - FahrenheitOffset) / FahrenheitPerCelsius);

    /// <summary>
    /// Creates a temperature from a value in Kelvin (K).
    /// </summary>
    /// <param name="value">The temperature in Kelvin.</param>
    /// <returns>The temperature.</returns>
    public static Temperature FromKelvin(double value) => new(value - KelvinOffset);

    /// <inheritdoc />
    public int CompareTo(Temperature other) => Celsius.CompareTo(other.Celsius);

    /// <summary>
    /// Returns the temperature in degrees Celsius as text, for example <c>90 °C</c>.
    /// </summary>
    /// <returns>The temperature as text.</returns>
    public override string ToString() => ToString(null, null);

    /// <summary>
    /// Returns the temperature in degrees Celsius as text, using the specified number format.
    /// </summary>
    /// <param name="format">The format of the number, or <c>null</c> to show up to two decimal places.</param>
    /// <param name="formatProvider">The culture to use, or <c>null</c> to use the current culture.</param>
    /// <returns>The temperature as text.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider) => UnitFormatter.Format(Celsius, "°C", format, formatProvider);

    #endregion

    #region Operators

    /// <summary>
    /// Checks if the first temperature is lower than the second one.
    /// </summary>
    public static bool operator <(Temperature left, Temperature right) => left.Celsius < right.Celsius;

    /// <summary>
    /// Checks if the first temperature is higher than the second one.
    /// </summary>
    public static bool operator >(Temperature left, Temperature right) => left.Celsius > right.Celsius;

    /// <summary>
    /// Checks if the first temperature is lower than or equal to the second one.
    /// </summary>
    public static bool operator <=(Temperature left, Temperature right) => left.Celsius <= right.Celsius;

    /// <summary>
    /// Checks if the first temperature is higher than or equal to the second one.
    /// </summary>
    public static bool operator >=(Temperature left, Temperature right) => left.Celsius >= right.Celsius;

    #endregion
}