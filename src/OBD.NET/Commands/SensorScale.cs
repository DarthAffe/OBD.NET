using OBD.NET.Units;
using OBD.NET.Values;

namespace OBD.NET.Commands;

/// <summary>
/// Tells how the car scales the values of some sensors. The default is the scale defined by the standard.
/// </summary>
/// <param name="Sensors">The value of <see cref="Pids.SensorMaximums"/>.</param>
/// <param name="MassAirFlow">The value of <see cref="Pids.MassAirFlowMaximum"/>.</param>
internal readonly record struct SensorScale(SensorMaximums Sensors, MassFlow? MassAirFlow);