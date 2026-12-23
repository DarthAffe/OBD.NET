using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Units;

namespace OBD.NET.Tests.Units;

[TestClass]
public class RotationalSpeedTests
{
    #region Constants

    private const double Tolerance = 1e-9;

    #endregion

    #region Methods

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(60, 6.283185307179586)]
    [DataRow(3000, 314.1592653589793)]
    public void Converts_between_all_units(double revolutionsPerMinute, double radiansPerSecond)
    {
        RotationalSpeed[] rotationalSpeeds = [RotationalSpeed.FromRevolutionsPerMinute(revolutionsPerMinute), RotationalSpeed.FromRadiansPerSecond(radiansPerSecond)];

        foreach (RotationalSpeed rotationalSpeed in rotationalSpeeds)
        {
            Assert.AreEqual(revolutionsPerMinute, rotationalSpeed.RevolutionsPerMinute, Tolerance);
            Assert.AreEqual(radiansPerSecond, rotationalSpeed.RadiansPerSecond, Tolerance);
        }
    }

    [TestMethod]
    public void Compares_by_value()
    {
        RotationalSpeed slow = RotationalSpeed.FromRevolutionsPerMinute(800);
        RotationalSpeed fast = RotationalSpeed.FromRevolutionsPerMinute(6500);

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

        RotationalSpeed sameAsSlow = RotationalSpeed.FromRevolutionsPerMinute(800);
        Assert.IsTrue(slow == sameAsSlow);
        Assert.IsTrue(slow <= sameAsSlow);
        Assert.IsTrue(slow >= sameAsSlow);
        Assert.AreEqual(0, slow.CompareTo(sameAsSlow));
    }

    [TestMethod]
    public void Formats_as_revolutions_per_minute()
    {
        Assert.AreEqual("3000 rpm", RotationalSpeed.FromRevolutionsPerMinute(3000).ToString(null, CultureInfo.InvariantCulture));
        Assert.AreEqual("827.25 rpm", RotationalSpeed.FromRevolutionsPerMinute(827.25).ToString(null, CultureInfo.InvariantCulture));
    }

    #endregion
}