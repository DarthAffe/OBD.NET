using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class VolumeFlowTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(3.785411784, 1)]
    [DataRow(378.5411784, 100)]
    public void Converts_between_all_units(double litersPerHour, double gallonsPerHour)
    {
        VolumeFlow[] volumeFlows = [VolumeFlow.FromLitersPerHour(litersPerHour), VolumeFlow.FromGallonsPerHour(gallonsPerHour)];

        foreach (VolumeFlow volumeFlow in volumeFlows)
        {
            Assert.AreEqual(litersPerHour, volumeFlow.LitersPerHour, Tolerance);
            Assert.AreEqual(gallonsPerHour, volumeFlow.GallonsPerHour, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        VolumeFlow low = VolumeFlow.FromLitersPerHour(0.8);
        VolumeFlow high = VolumeFlow.FromLitersPerHour(90);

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

        VolumeFlow sameAsLow = VolumeFlow.FromLitersPerHour(0.8);
        Assert.IsTrue(low == sameAsLow);
        Assert.IsTrue(low <= sameAsLow);
        Assert.IsTrue(low >= sameAsLow);
        Assert.AreEqual(0, low.CompareTo(sameAsLow));
    }

    [TestMethod]
    public void Formats_as_liters_per_hour()
    {
        Assert.AreEqual("8.5 L/h", VolumeFlow.FromLitersPerHour(8.5).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("3212.75 L/h", VolumeFlow.FromLitersPerHour(3212.75).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}