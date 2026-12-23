using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class MassConcentrationTests
{
    #region Methods

    [TestMethod]
    public void Keeps_the_value()
        => Assert.AreEqual(1.25, MassConcentration.FromMilligramsPerCubicMeter(1.25).MilligramsPerCubicMeter);

    [TestMethod]
    public void Compares_by_value()
    {
        MassConcentration low = MassConcentration.FromMilligramsPerCubicMeter(0.8);
        MassConcentration high = MassConcentration.FromMilligramsPerCubicMeter(90);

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

        MassConcentration sameAsLow = MassConcentration.FromMilligramsPerCubicMeter(0.8);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_milligrams_per_cubic_meter()
    {
        Assert.AreEqual("1.25 mg/m³", MassConcentration.FromMilligramsPerCubicMeter(1.25).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("819.19 mg/m³", MassConcentration.FromMilligramsPerCubicMeter(819.1875).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}