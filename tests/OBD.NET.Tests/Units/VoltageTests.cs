using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class VoltageTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(14.4, 14400)]
    [DataRow(-0.5, -500)]
    public void Converts_between_all_units(double volts, double millivolts)
    {
        Voltage[] voltages = [Voltage.FromVolts(volts), Voltage.FromMillivolts(millivolts)];

        foreach (Voltage voltage in voltages)
        {
            Assert.AreEqual(volts, voltage.Volts, Tolerance);
            Assert.AreEqual(millivolts, voltage.Millivolts, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Voltage low = Voltage.FromVolts(11.8);
        Voltage high = Voltage.FromVolts(14.4);

        Assert.IsTrue(low < high);
        Assert.IsFalse(high < low);
        Assert.IsTrue(high > low);
        Assert.IsFalse(low > high);
        Assert.IsTrue(low <= high);
        Assert.IsFalse(high <= low);
        Assert.IsTrue(high >= low);
        Assert.IsFalse(low >= high);
        Assert.IsTrue(low != high);
        Assert.IsTrue(low.CompareTo(high) < 0);

        Voltage sameAsLow = Voltage.FromVolts(11.8);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_volts()
    {
        Assert.AreEqual("14.4 V", Voltage.FromVolts(14.4).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("0.46 V", Voltage.FromVolts(0.455).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}