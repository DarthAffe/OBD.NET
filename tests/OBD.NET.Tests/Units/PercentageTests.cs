using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class PercentageTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(39.2, 0.392)]
    [DataRow(-25, -0.25)]
    public void Converts_between_all_units(double percent, double fraction)
    {
        Percentage[] percentages = [Percentage.FromPercent(percent), Percentage.FromFraction(fraction)];

        foreach (Percentage percentage in percentages)
        {
            Assert.AreEqual(percent, percentage.Percent, Tolerance);
            Assert.AreEqual(fraction, percentage.Fraction, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Percentage low = Percentage.FromPercent(-100);
        Percentage high = Percentage.FromPercent(39.2);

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

        Percentage sameAsLow = Percentage.FromPercent(-100);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_percent()
    {
        Assert.AreEqual("39.2 %", Percentage.FromPercent(39.2).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("-100 %", Percentage.FromPercent(-100).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}