using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class MassTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(500, 0.5)]
    [DataRow(1250, 1.25)]
    public void Converts_between_all_units(double milligrams, double grams)
    {
        Mass[] masses = [Mass.FromMilligrams(milligrams), Mass.FromGrams(grams)];

        foreach (Mass mass in masses)
        {
            Assert.AreEqual(milligrams, mass.Milligrams, Tolerance);
            Assert.AreEqual(grams, mass.Grams, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Mass low = Mass.FromMilligrams(0.25);
        Mass high = Mass.FromMilligrams(12.5);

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

        Mass sameAsLow = Mass.FromMilligrams(0.25);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_milligrams()
    {
        Assert.AreEqual("0.25 mg", Mass.FromMilligrams(0.25).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("12.5 mg", Mass.FromMilligrams(12.5).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}