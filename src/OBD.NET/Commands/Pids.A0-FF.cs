using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

public static partial class Pids
{
    #region Properties & Fields

    /// <summary>
    /// PID A0: The numbers of the PIDs from A1 to C0 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPidsA1ToC0 = CreateSupportedPids(0xA0, "Supported PIDs A1-C0");

    /// <summary>
    /// PID A2: The mass of the fuel injected into a cylinder per stroke.
    /// </summary>
    public static readonly Pid<Mass> CylinderFuelMassPerStroke = new(0xA2, "Cylinder fuel mass per stroke", 2, d => Mass.FromMilligrams(d.UInt16(0) / 32.0))
    {
        Range = new(Mass.FromMilligrams(0), Mass.FromMilligrams(2047.96875))
    };

    /// <summary>
    /// PID A4: The gear the transmission is in.
    /// </summary>
    public static readonly Pid<TransmissionGear> TransmissionGear = new(0xA4, "Transmission gear", 4, d
        => new TransmissionGear(d.Bit(0, 0) ? d[1] >> 4 : null,
                                d.Bit(0, 1) ? d.UInt16(2) / 1000.0 : null));

    /// <summary>
    /// PID A5: The commanded dosing of the diesel exhaust fluid (DEF, for example AdBlue), or <c>null</c> if the car does not report it. Can be up to 127.5 %.
    /// </summary>
    public static readonly Pid<Percentage?> CommandedDieselExhaustFluidDosing = new(0xA5, "Commanded diesel exhaust fluid dosing", 4, d
        => d.Bit(0, 0) ? Percentage.FromPercent(d[1] / 2.0) : null);

    /// <summary>
    /// PID A6: The distance the car has traveled over its whole life.
    /// </summary>
    public static readonly Pid<Distance> Odometer = new(0xA6, "Odometer", 4, d => Distance.FromKilometers(d.UInt32(0) / 10.0))
    {
        Range = new(Distance.FromKilometers(0), Distance.FromKilometers(429496729.5))
    };

    /// <summary>
    /// PID A9: Whether the anti-lock braking system (ABS) is disabled by a switch, or <c>null</c> if the car does not report it.
    /// </summary>
    public static readonly Pid<bool?> AbsDisabledBySwitch = new(0xA9, "ABS disabled by switch", 4, d => d.Bit(0, 0) ? d.Bit(1, 0) : null);

    /// <summary>
    /// PID C0: The numbers of the PIDs from C1 to E0 that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPidsC1ToE0 = CreateSupportedPids(0xC0, "Supported PIDs C1-E0");

    /// <summary>
    /// PID C7: The distance traveled since the software of the control module was updated or the module was replaced.
    /// </summary>
    public static readonly Pid<Distance> DistanceTraveledSinceReflash = CreateDistance(0xC7, "Distance traveled since reflash or module replacement");

    /// <summary>
    /// PID E0: The numbers of the PIDs from E1 to FF that are supported.
    /// </summary>
    public static readonly Pid<IReadOnlyList<byte>> SupportedPidsE1ToFF = CreateSupportedPids(0xE0, "Supported PIDs E1-FF");

    #endregion
}