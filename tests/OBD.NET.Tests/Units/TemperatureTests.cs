using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class TemperatureTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(-40, -40, 233.15)]
    [DataRow(0, 32, 273.15)]
    [DataRow(100, 212, 373.15)]
    public void Converts_between_all_units(double celsius, double fahrenheit, double kelvin)
    {
        Temperature[] temperatures = [Temperature.FromCelsius(celsius), Temperature.FromFahrenheit(fahrenheit), Temperature.FromKelvin(kelvin)];

        foreach (Temperature temperature in temperatures)
        {
            Assert.AreEqual(celsius, temperature.Celsius, Tolerance);
            Assert.AreEqual(fahrenheit, temperature.Fahrenheit, Tolerance);
            Assert.AreEqual(kelvin, temperature.Kelvin, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Temperature cold = Temperature.FromCelsius(-10);
        Temperature hot = Temperature.FromCelsius(90);

        Assert.IsTrue(cold < hot);
        Assert.IsFalse(hot < cold);
        Assert.IsTrue(hot > cold);
        Assert.IsFalse(cold > hot);
        Assert.IsTrue(cold <= hot);
        Assert.IsFalse(hot <= cold);
        Assert.IsTrue(hot >= cold);
        Assert.IsFalse(cold >= hot);
        Assert.IsTrue(cold != hot);
        Assert.IsTrue(cold.CompareTo(hot) < 0);

        Temperature sameAsCold = Temperature.FromCelsius(-10);
        Assert.IsTrue(cold == sameAsCold);
        Assert.IsTrue(cold <= sameAsCold);
        Assert.IsTrue(cold >= sameAsCold);
        Assert.AreEqual(0, cold.CompareTo(sameAsCold));
    }

    [TestMethod]
    public void Formats_as_degrees_celsius()
    {
        Assert.AreEqual("-40 °C", Temperature.FromCelsius(-40).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("90.5 °C", Temperature.FromCelsius(90.5).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}