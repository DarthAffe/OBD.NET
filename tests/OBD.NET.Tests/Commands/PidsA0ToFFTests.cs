using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;
using OBD.NET.Units;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class PidsA0ToFFTests
{
    #region Methods

    [TestMethod]
    public void Reads_supported_pids()
    {
        Assert.AreEqual(0xA0, Pids.SupportedPidsA1ToC0.Id);
        CollectionAssert.AreEqual(new byte[] { 0xA1, 0xAD, 0xBD, 0xC0 }, Pids.SupportedPidsA1ToC0.Decode([0x80, 0x08, 0x00, 0x09]).ToArray());

        Assert.AreEqual(0xC0, Pids.SupportedPidsC1ToE0.Id);
        CollectionAssert.AreEqual(new byte[] { 0xC1, 0xCD, 0xDD, 0xE0 }, Pids.SupportedPidsC1ToE0.Decode([0x80, 0x08, 0x00, 0x09]).ToArray());

        Assert.AreEqual(0xE0, Pids.SupportedPidsE1ToFF.Id);
        CollectionAssert.AreEqual(new byte[] { 0xE1, 0xED, 0xFD }, Pids.SupportedPidsE1ToFF.Decode([0x80, 0x08, 0x00, 0x08]).ToArray());
    }

    [TestMethod]
    public void Ignores_the_supported_pid_after_ff()
        => CollectionAssert.AreEqual(Enumerable.Range(0xE1, 31).Select(id => (byte)id).ToArray(), Pids.SupportedPidsE1ToFF.Decode([0xFF, 0xFF, 0xFF, 0xFF]).ToArray());

    [TestMethod]
    public void Reads_cylinder_fuel_mass_per_stroke()
        => PidAssert.HasRange(Pids.CylinderFuelMassPerStroke, 0xA2,
                              ("0000", Mass.FromMilligrams(0)),
                              ("0190", Mass.FromMilligrams(12.5)),
                              ("FFFF", Mass.FromMilligrams(2047.96875)));

    [TestMethod]
    public void Reads_transmission_gear()
        => PidAssert.Decodes(Pids.TransmissionGear, 0xA4,
                             ("00FFFFFF", new(null, null)),
                             ("03000000", new(0, 0)),
                             ("03200BAF", new(2, 2.991)),
                             ("0330FFFF", new(3, 65.535)),
                             ("0140063A", new(4, null)),
                             ("0240063A", new(null, 1.594)),
                             ("03FFFFFF", new(15, 65.535)));

    [TestMethod]
    public void Reads_commanded_diesel_exhaust_fluid_dosing()
        => PidAssert.Decodes(Pids.CommandedDieselExhaustFluidDosing, 0xA5,
                             ("00FFFFFF", null),
                             ("01000000", Percentage.FromPercent(0)),
                             ("01410000", Percentage.FromPercent(32.5)),
                             ("01FFFFFF", Percentage.FromPercent(127.5)));

    [TestMethod]
    public void Reads_odometer()
        => PidAssert.HasRange(Pids.Odometer, 0xA6,
                              ("00000000", Distance.FromKilometers(0)),
                              ("0012D687", Distance.FromKilometers(123456.7)),
                              ("FFFFFFFF", Distance.FromKilometers(429496729.5)));

    [TestMethod]
    public void Reads_abs_disabled_by_switch()
        => PidAssert.Decodes(Pids.AbsDisabledBySwitch, 0xA9,
                             ("00FFFFFF", null),
                             ("01000000", false),
                             ("01FEFFFF", false),
                             ("01010000", true));

    [TestMethod]
    public void Reads_distance_traveled_since_reflash()
        => PidAssert.HasRange(Pids.DistanceTraveledSinceReflash, 0xC7,
                              ("0000", Distance.FromKilometers(0)),
                              ("2710", Distance.FromKilometers(10000)),
                              ("FFFF", Distance.FromKilometers(65535)));

    #endregion
}