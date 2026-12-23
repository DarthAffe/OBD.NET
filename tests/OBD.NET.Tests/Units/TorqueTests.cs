using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class TorqueTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(400, 295.02485971090616)]
    [DataRow(-100, -73.75621492772654)]
    public void Converts_between_all_units(double newtonMeters, double poundFeet)
    {
        Torque[] torques = [Torque.FromNewtonMeters(newtonMeters), Torque.FromPoundFeet(poundFeet)];

        foreach (Torque torque in torques)
        {
            Assert.AreEqual(newtonMeters, torque.NewtonMeters, Tolerance);
            Assert.AreEqual(poundFeet, torque.PoundFeet, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Torque low = Torque.FromNewtonMeters(-50);
        Torque high = Torque.FromNewtonMeters(400);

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

        Torque sameAsLow = Torque.FromNewtonMeters(-50);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_newton_meters()
    {
        Assert.AreEqual("400 Nm", Torque.FromNewtonMeters(400).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("-12.5 Nm", Torque.FromNewtonMeters(-12.5).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}