using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class PidTests
{
    #region Properties & Fields

    private static readonly Pid<Pressure> Sensor = new(0xE1, "My sensor", 2, d => Pressure.FromKilopascals(d.UInt16(0) / 10.0));

    #endregion

    #region Methods

    [TestMethod]
    public void Is_a_command_of_service_01()
    {
        Assert.AreEqual(0x01, Sensor.Service);
        CollectionAssert.AreEqual(new byte[] { 0xE1 }, Sensor.Parameters.ToArray());
        Assert.AreEqual(0xE1, Sensor.Id);
        Assert.AreEqual("My sensor", Sensor.Name);
        Assert.AreEqual(2, Sensor.Length);
    }

    [TestMethod]
    public void Decodes_the_value()
    {
        Assert.AreEqual(Pressure.FromKilopascals(101.3), Sensor.Decode([0x03, 0xF5]));
        Assert.ThrowsExactly<ArgumentException>(() => Sensor.Decode([0x03]));
    }

    [TestMethod]
    public void Has_an_optional_range()
    {
        Assert.IsNull(Sensor.Range);

        Pid<Speed> speed = new(0x0D, "Speed", 1, d => Speed.FromKilometersPerHour(d[0]))
        {
            Range = new(Speed.FromKilometersPerHour(0), Speed.FromKilometersPerHour(255))
        };

        Assert.AreEqual(Speed.FromKilometersPerHour(0), speed.Range?.Minimum);
        Assert.AreEqual(Speed.FromKilometersPerHour(255), speed.Range?.Maximum);
    }

    [TestMethod]
    public void Can_be_listed_with_different_value_types()
    {
        Pid[] pids = [Sensor, new Pid<int>(0xE2, "My counter", 1, d => d[0])];

        Assert.AreEqual("My sensor, My counter", string.Join<Pid>(", ", pids));
    }

    [TestMethod]
    public void Rejects_a_missing_decode_function()
        => Assert.ThrowsExactly<ArgumentNullException>(() => new Pid<int>(0xE1, "Test", 1, (Func<ObdData, int>)null!));

    #endregion
}