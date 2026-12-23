using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class SpeedTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(160.9344, 100, 44.704)]
    [DataRow(-36, -22.369362920544, -10)]
    public void Converts_between_all_units(double kilometersPerHour, double milesPerHour, double metersPerSecond)
    {
        Speed[] speeds = [Speed.FromKilometersPerHour(kilometersPerHour), Speed.FromMilesPerHour(milesPerHour), Speed.FromMetersPerSecond(metersPerSecond)];

        foreach (Speed speed in speeds)
        {
            Assert.AreEqual(kilometersPerHour, speed.KilometersPerHour, Tolerance);
            Assert.AreEqual(milesPerHour, speed.MilesPerHour, Tolerance);
            Assert.AreEqual(metersPerSecond, speed.MetersPerSecond, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Speed slow = Speed.FromKilometersPerHour(50);
        Speed fast = Speed.FromKilometersPerHour(100);

        Assert.IsTrue(slow < fast);
        Assert.IsFalse(fast < slow);
        Assert.IsTrue(fast > slow);
        Assert.IsFalse(slow > fast);
        Assert.IsTrue(slow <= fast);
        Assert.IsFalse(fast <= slow);
        Assert.IsTrue(fast >= slow);
        Assert.IsFalse(slow >= fast);
        Assert.IsTrue(slow != fast);
        Assert.IsTrue(slow.CompareTo(fast) < 0);

        Speed sameAsSlow = Speed.FromKilometersPerHour(50);
        Assert.IsTrue(slow == sameAsSlow);
        Assert.IsTrue(slow <= sameAsSlow);
        Assert.IsTrue(slow >= sameAsSlow);
        Assert.AreEqual(0, slow.CompareTo(sameAsSlow));
    }

    [TestMethod]
    public void Formats_as_kilometers_per_hour()
    {
        Assert.AreEqual("88 km/h", Speed.FromKilometersPerHour(88).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("88.0 km/h", Speed.FromKilometersPerHour(88).ToString("0.0", CultureInfo.InvariantCulture));
    }

    #endregion
}