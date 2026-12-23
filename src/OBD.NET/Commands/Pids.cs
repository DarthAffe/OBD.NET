using System.Collections.Generic;
using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

/// <summary>
/// Contains the PIDs defined by the OBD-II standard. Which of them are available depends on the car.
/// </summary>
public static partial class Pids
{
    #region Methods

    // The order in which static fields of different files are initialized is undefined, so everything shared between them has to be a method.

    private static Pid<IReadOnlyList<byte>> CreateSupportedPids(byte id, string name)
        => new(id, name, 4, d =>
        {
            List<byte> supportedPids = [];
            for (int i = 0; i < 32; i++)
                if (d.Bit(i / 8, 7 - (i % 8)))
                    supportedPids.Add((byte)(id + 1 + i));

            return supportedPids;
        });

    private static Pid<Percentage> CreatePercentage(byte id, string name)
        => new(id, name, 1, d => Percentage.FromPercent(d[0] * 100 / 255.0))
        {
            Range = new(Percentage.FromPercent(0), Percentage.FromPercent(100))
        };

    private static Pid<Percentage> CreateFuelTrim(byte id, string name)
        => new(id, name, 1, d => DecodeFuelTrim(d[0]))
        {
            Range = new(Percentage.FromPercent(-100), Percentage.FromPercent(99.21875))
        };

    private static Pid<Temperature> CreateTemperature(byte id, string name)
        => new(id, name, 1, d => Temperature.FromCelsius(d[0] - 40))
        {
            Range = new(Temperature.FromCelsius(-40), Temperature.FromCelsius(215))
        };

    private static Pid<OxygenSensorVoltage> CreateOxygenSensorVoltage(byte id, string name)
        => new(id, name, 2, d => new OxygenSensorVoltage(Voltage.FromVolts(d[0] / 200.0), d[1] == 0xFF ? null : DecodeFuelTrim(d[1])));

    private static Percentage DecodeFuelTrim(byte value) => Percentage.FromPercent((value / 1.28) - 100);

    #endregion
}