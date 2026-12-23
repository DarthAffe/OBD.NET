using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class PressureTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0, 0, 0)]
    [DataRow(100, 100000, 1, 14.503773773021)]
    [DataRow(-8.192, -8192, -0.08192, -1.188149147486)]
    public void Converts_between_all_units(double kilopascals, double pascals, double bar, double poundsPerSquareInch)
    {
        Pressure[] pressures =
        [
            Pressure.FromKilopascals(kilopascals),
            Pressure.FromPascals(pascals),
            Pressure.FromBar(bar),
            Pressure.FromPoundsPerSquareInch(poundsPerSquareInch)
        ];

        foreach (Pressure pressure in pressures)
        {
            Assert.AreEqual(kilopascals, pressure.Kilopascals, Tolerance);
            Assert.AreEqual(pascals, pressure.Pascals, Tolerance * 1000);
            Assert.AreEqual(bar, pressure.Bar, Tolerance);
            Assert.AreEqual(poundsPerSquareInch, pressure.PoundsPerSquareInch, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Pressure low = Pressure.FromKilopascals(30);
        Pressure high = Pressure.FromKilopascals(250);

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

        Pressure sameAsLow = Pressure.FromKilopascals(30);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_kilopascals()
    {
        Assert.AreEqual("101.3 kPa", Pressure.FromKilopascals(101.3).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("5177.27 kPa", Pressure.FromKilopascals(5177.265).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}