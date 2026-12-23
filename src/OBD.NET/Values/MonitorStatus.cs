namespace OBD.NET.Values;

/// <summary>
/// Represents the check-engine light, the number of trouble codes and the readiness of one ECU.
/// </summary>
/// <remarks>
/// The ECU is ready for an emission test if <see cref="Incomplete"/> is <see cref="ReadinessTests.None"/>. Some countries also accept a few incomplete tests.
/// </remarks>
/// <param name="MilOn">Whether the ECU requests the check-engine light (MIL) to be on.</param>
/// <param name="TroubleCodeCount">The number of confirmed trouble codes stored in the ECU.</param>
/// <param name="CompressionIgnition">Whether the engine is a diesel engine (compression ignition) and not a gasoline engine (spark ignition).</param>
/// <param name="Supported">The tests the ECU supports.</param>
/// <param name="Incomplete">The supported tests that were not completed since the trouble codes were cleared.</param>
public readonly record struct MonitorStatus(bool MilOn, int TroubleCodeCount, bool CompressionIgnition, ReadinessTests Supported, ReadinessTests Incomplete);