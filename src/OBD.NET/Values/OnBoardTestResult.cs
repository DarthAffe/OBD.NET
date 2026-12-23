using System.Globalization;

namespace OBD.NET.Values;

/// <summary>
/// Represents the latest result of a test the car uses to check its own emission control. They are read with <see cref="ObdClient.ReadTestResults"/>.
/// </summary>
/// <param name="Name">
/// What was tested, for example "Catalyst bank 1, test 84". Most tests are defined by the manufacturer, so they only have a number, which is always written in hexadecimal digits.
/// </param>
/// <param name="MonitorId">
/// The number of the tested system (OBDMID), for example 0x21 for the catalyst of bank 1. For cars without CAN this only exists for the tests of the oxygen sensors, which use the same numbers.
/// </param>
/// <param name="TestId">The number of the test (TID). The meaning of numbers from 0x80 depends on the manufacturer. For cars without CAN this is true for all tests with a <paramref name="ComponentId"/>.</param>
/// <param name="ComponentId">The number of the tested component (CID), which depends on the manufacturer. It only exists for cars without CAN.</param>
/// <param name="Value">The measured value.</param>
/// <param name="Minimum">The lowest allowed value, or <c>null</c> if there is none.</param>
/// <param name="Maximum">The highest allowed value, or <c>null</c> if there is none.</param>
/// <param name="Unit">
/// The unit of the value and its limits, for example "V". It is empty for numbers without a unit, such as counts and ratios.
/// If it is <c>null</c>, only the manufacturer knows how to convert the numbers and they are returned as the car has sent them.
/// </param>
/// <param name="Status">Whether the value is within the limits.</param>
public sealed record OnBoardTestResult(
    string Name,
    byte? MonitorId,
    byte TestId,
    byte? ComponentId,
    double Value,
    double? Minimum,
    double? Maximum,
    string? Unit,
    OnBoardTestStatus Status)
{
    #region Methods

    /// <summary>
    /// Returns the name, the value, the limits and the status of the test.
    /// </summary>
    /// <returns>For example "Oxygen sensor bank 1 sensor 1, rich to lean switch time: 0.072 s (0 to 0.1), Passed".</returns>
    public override string ToString()
    {
        string limits = (Minimum, Maximum) switch
        {
            (double minimum, double maximum) => $" ({Format(minimum)} to {Format(maximum)})",
            (double minimum, null) => $" (at least {Format(minimum)})",
            (null, double maximum) => $" (at most {Format(maximum)})",
            _ => ""
        };

        return $"{Name}: {Format(Value)}{(string.IsNullOrEmpty(Unit) ? "" : $" {Unit}")}{limits}, {Status}";
    }

    // Some values are much smaller than the ones of the PIDs.
    private static string Format(double value) => value.ToString("0.######", CultureInfo.CurrentCulture);

    #endregion
}