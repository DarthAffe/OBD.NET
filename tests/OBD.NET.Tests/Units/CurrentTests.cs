using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class CurrentTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(500, 0.5)]
    [DataRow(-128, -0.128)]
    public void Converts_between_all_units(double milliamperes, double amperes)
    {
        Current[] currents = [Current.FromMilliamperes(milliamperes), Current.FromAmperes(amperes)];

        foreach (Current current in currents)
        {
            Assert.AreEqual(milliamperes, current.Milliamperes, Tolerance);
            Assert.AreEqual(amperes, current.Amperes, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Current low = Current.FromMilliamperes(-128);
        Current high = Current.FromMilliamperes(0.5);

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

        Current sameAsLow = Current.FromMilliamperes(-128);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_milliamperes()
    {
        Assert.AreEqual("-128 mA", Current.FromMilliamperes(-128).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("0.5 mA", Current.FromMilliamperes(0.5).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}