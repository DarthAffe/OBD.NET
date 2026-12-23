using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class DistanceTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(1.609344, 1609.344, 1)]
    [DataRow(160.9344, 160934.4, 100)]
    public void Converts_between_all_units(double kilometers, double meters, double miles)
    {
        Distance[] distances = [Distance.FromKilometers(kilometers), Distance.FromMeters(meters), Distance.FromMiles(miles)];

        foreach (Distance distance in distances)
        {
            Assert.AreEqual(kilometers, distance.Kilometers, Tolerance);
            Assert.AreEqual(meters, distance.Meters, Tolerance);
            Assert.AreEqual(miles, distance.Miles, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Distance near = Distance.FromKilometers(12);
        Distance far = Distance.FromKilometers(65535);

        Assert.IsTrue(near < far);
        Assert.IsFalse(far < near);
        Assert.IsTrue(far > near);
        Assert.IsFalse(near > far);
        Assert.IsTrue(near <= far);
        Assert.IsFalse(far <= near);
        Assert.IsTrue(far >= near);
        Assert.IsFalse(near >= far);
        Assert.IsTrue(near != far);
        Assert.IsTrue(near.CompareTo(far) < 0);

        Distance sameAsNear = Distance.FromKilometers(12);
        Assert.IsTrue(near == sameAsNear);
        Assert.IsTrue(near <= sameAsNear);
        Assert.IsTrue(near >= sameAsNear);
        Assert.AreEqual(0, near.CompareTo(sameAsNear));
    }

    [TestMethod]
    public void Formats_as_kilometers()
    {
        Assert.AreEqual("120 km", Distance.FromKilometers(120).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("0.1 km", Distance.FromKilometers(0.1).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}