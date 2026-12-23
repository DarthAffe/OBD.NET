namespace OBD.NET.Protocol;

/// <summary>
/// Converts the numbers of an on-board test. The factor is a fraction, because this avoids results such as 0.30000000000000004.
/// </summary>
/// <param name="Unit">The unit, empty if there is none, or <c>null</c> if it is unknown.</param>
/// <param name="Multiplier">The number to multiply with.</param>
/// <param name="Divisor">The number to divide by.</param>
/// <param name="Offset">The number that is added before.</param>
internal readonly record struct OnBoardTestScale(string? Unit, int Multiplier = 1, int Divisor = 1, int Offset = 0)
{
    #region Methods

    public double Convert(int value) => (double)(value + Offset) * Multiplier / Divisor;

    /// <summary>
    /// Returns the scale for a car with CAN.
    /// </summary>
    /// <param name="id">The unit and scaling ID the car has sent. From 0x80 the numbers are signed.</param>
    /// <returns>The scale.</returns>
    public static OnBoardTestScale Get(byte id) => id switch
    {
        // Numbers without a unit
        0x01 or 0x81 => new OnBoardTestScale(""),
        0x02 or 0x82 => new OnBoardTestScale("", 1, 10),
        0x03 or 0x83 => new OnBoardTestScale("", 1, 100),
        0x04 or 0x84 => new OnBoardTestScale("", 1, 1_000),
        0x05 or 0x85 => new OnBoardTestScale("", 305, 10_000_000),
        0x06 or 0x86 => new OnBoardTestScale("", 305, 1_000_000),

        // Speed
        0x07 => new OnBoardTestScale("rpm", 1, 4),
        0x08 => new OnBoardTestScale("km/h", 1, 100),
        0x09 => new OnBoardTestScale("km/h"),

        // Electricity
        0x0A or 0x8A => new OnBoardTestScale("V", 122, 1_000_000),
        0x0B or 0x8B => new OnBoardTestScale("V", 1, 1_000),
        0x0C or 0x8C => new OnBoardTestScale("V", 1, 100),
        0x0D or 0x8D => new OnBoardTestScale("mA", 1, 256),
        0x0E or 0x8E => new OnBoardTestScale("A", 1, 1_000),
        0x0F => new OnBoardTestScale("A", 1, 100),
        0x13 => new OnBoardTestScale("Ω", 1, 1_000),
        0x14 => new OnBoardTestScale("Ω"),
        0x15 => new OnBoardTestScale("Ω", 1_000),
        0x26 => new OnBoardTestScale("V/ms", 1, 10_000),

        // Time and frequency
        0x10 or 0x90 => new OnBoardTestScale("s", 1, 1_000),
        0x11 => new OnBoardTestScale("s", 1, 10),
        0x12 => new OnBoardTestScale("s"),
        0x21 => new OnBoardTestScale("Hz", 1, 1_000),
        0x22 => new OnBoardTestScale("Hz"),
        0x23 => new OnBoardTestScale("Hz", 1_000),

        // Temperature, only the unsigned one starts at -40 °C
        0x16 => new OnBoardTestScale("°C", 1, 10, -400),
        0x96 => new OnBoardTestScale("°C", 1, 10),

        // Pressure
        0x17 => new OnBoardTestScale("kPa", 1, 100),
        0x18 => new OnBoardTestScale("kPa", 117, 10_000),
        0x19 => new OnBoardTestScale("kPa", 79, 1_000),
        0x1A => new OnBoardTestScale("kPa"),
        0x1B => new OnBoardTestScale("kPa", 10),
        0xFD => new OnBoardTestScale("kPa", 1, 1_000),
        0xFE => new OnBoardTestScale("Pa", 1, 4),
        0x29 or 0xA9 => new OnBoardTestScale("Pa/s", 1, 4),

        // Angle, distance and volume. The length is sent in inches.
        0x1C or 0x9C => new OnBoardTestScale("°", 1, 100),
        0x1D or 0x9D => new OnBoardTestScale("°", 1, 2),
        0x25 => new OnBoardTestScale("km"),
        0x31 => new OnBoardTestScale("L", 1, 1_000),
        0x32 => new OnBoardTestScale("mm", 7_747, 10_000_000),

        // Ratios: lambda, the air-fuel ratio itself, others and percentages
        0x1E => new OnBoardTestScale("λ", 305, 10_000_000),
        0x33 => new OnBoardTestScale("λ", 1, 4_096),
        0x1F => new OnBoardTestScale("", 1, 20),
        0x20 => new OnBoardTestScale("", 1, 256),
        0x2F or 0xAF => new OnBoardTestScale("%", 1, 100),
        0x30 => new OnBoardTestScale("%", 1_526, 1_000_000),
        0xB0 => new OnBoardTestScale("%", 3_052, 1_000_000),

        // Mass, per time, cylinder or stroke
        0x27 => new OnBoardTestScale("g/s", 1, 100),
        0x28 or 0xA8 => new OnBoardTestScale("g/s"),
        0x2A => new OnBoardTestScale("kg/h", 1, 1_000),
        0x2C => new OnBoardTestScale("g", 1, 100),
        0x2D => new OnBoardTestScale("mg", 1, 100),

        // Counts, switches and states (0 is false, 1 is true)
        0x24 or 0x2B or 0x2E => new OnBoardTestScale(""),

        _ => new OnBoardTestScale(null)
    };

    /// <summary>
    /// Returns the scale for a test of the oxygen sensors of a car without CAN.
    /// </summary>
    /// <param name="testId">The number of the test. For most of the ones defined by the manufacturer, it also tells the unit.</param>
    /// <returns>The scale.</returns>
    public static OnBoardTestScale GetForOxygenSensor(byte testId) => testId switch
    {
        (>= 0x01 and <= 0x04) or 0x07 or 0x08 or (>= 0x41 and <= 0x4F) => new OnBoardTestScale("V", 1, 200),
        0x05 or 0x06 or (>= 0x21 and <= 0x2F) => new OnBoardTestScale("s", 1, 250),
        0x09 or 0x0A or (>= 0x30 and <= 0x3F) => new OnBoardTestScale("s", 1, 25),
        >= 0x50 and <= 0x5F => new OnBoardTestScale("V", 1, 20),
        >= 0x61 and <= 0x6F => new OnBoardTestScale("Hz", 1, 10),
        >= 0x70 and <= 0x7F => new OnBoardTestScale(""),
        _ => new OnBoardTestScale(null)
    };

    #endregion
}