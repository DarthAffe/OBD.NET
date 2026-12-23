using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class AngleTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(180, 3.141592653589793)]
    [DataRow(-90, -1.5707963267948966)]
    public void Converts_between_all_units(double degrees, double radians)
    {
        Angle[] angles = [Angle.FromDegrees(degrees), Angle.FromRadians(radians)];

        foreach (Angle angle in angles)
        {
            Assert.AreEqual(degrees, angle.Degrees, Tolerance);
            Assert.AreEqual(radians, angle.Radians, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        Angle small = Angle.FromDegrees(-64);
        Angle large = Angle.FromDegrees(26.5);

        Assert.IsTrue(small < large);
        Assert.IsFalse(large < small);
        Assert.IsTrue(large > small);
        Assert.IsFalse(small > large);
        Assert.IsTrue(small <= large);
        Assert.IsFalse(large <= small);
        Assert.IsTrue(large >= small);
        Assert.IsFalse(small >= large);
        Assert.IsTrue(small != large);
        Assert.IsTrue(small.CompareTo(large) < 0);

        Angle sameAsSmall = Angle.FromDegrees(-64);
        Assert.IsTrue(small == sameAsSmall);
        Assert.IsTrue(small <= sameAsSmall);
        Assert.IsTrue(small >= sameAsSmall);
        Assert.AreEqual(0, small.CompareTo(sameAsSmall));
    }

    [TestMethod]
    public void Formats_as_degrees()
    {
        Assert.AreEqual("12.5°", Angle.FromDegrees(12.5).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("-64°", Angle.FromDegrees(-64).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}