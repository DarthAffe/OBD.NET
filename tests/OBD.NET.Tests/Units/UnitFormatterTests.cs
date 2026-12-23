using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class UnitFormatterTests
{
    #region Methods

    [TestMethod]
    public void Uses_the_current_culture_by_default()
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Pressure pressure = Pressure.FromKilopascals(101.3);

            Assert.AreEqual("101,3 kPa", pressure.ToString());
            Assert.AreEqual("101,30 kPa", $"{pressure:0.00}");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [TestMethod]
    [DataRow(null, "12.35 km/h")]
    [DataRow("", "12.35 km/h")]
    [DataRow("0", "12 km/h")]
    [DataRow("0.0000", "12.3456 km/h")]
    public void Applies_the_number_format(string? format, string expected)
        => Assert.AreEqual(expected, Speed.FromKilometersPerHour(12.3456).ToString(format, CultureInfo.InvariantCulture));

    #endregion
}