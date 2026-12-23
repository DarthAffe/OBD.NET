using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class MassFlowTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(100, 360, 13.22773573109285)]
    [DataRow(453.59237, 1632.932532, 60)]
    public void Converts_between_all_units(double gramsPerSecond, double kilogramsPerHour, double poundsPerMinute)
    {
        MassFlow[] massFlows = [MassFlow.FromGramsPerSecond(gramsPerSecond), MassFlow.FromKilogramsPerHour(kilogramsPerHour), MassFlow.FromPoundsPerMinute(poundsPerMinute)];

        foreach (MassFlow massFlow in massFlows)
        {
            Assert.AreEqual(gramsPerSecond, massFlow.GramsPerSecond, Tolerance);
            Assert.AreEqual(kilogramsPerHour, massFlow.KilogramsPerHour, Tolerance);
            Assert.AreEqual(poundsPerMinute, massFlow.PoundsPerMinute, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        MassFlow low = MassFlow.FromGramsPerSecond(2.5);
        MassFlow high = MassFlow.FromGramsPerSecond(250);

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

        MassFlow sameAsLow = MassFlow.FromGramsPerSecond(2.5);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_grams_per_second()
    {
        Assert.AreEqual("12.5 g/s", MassFlow.FromGramsPerSecond(12.5).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("655.35 g/s", MassFlow.FromGramsPerSecond(655.35).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}