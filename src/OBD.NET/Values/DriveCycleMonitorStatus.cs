namespace OBD.NET.Values;

/// <summary>
/// Represents the progress of the readiness tests of one ECU in the current drive cycle.
/// </summary>
/// <remarks>
/// This does not tell which tests the ECU supports. <see cref="MonitorStatus.Supported"/> does.
/// </remarks>
/// <param name="CompressionIgnition">Whether the engine is a diesel engine (compression ignition) and not a gasoline engine (spark ignition).</param>
/// <param name="Enabled">The tests that are enabled in this drive cycle.</param>
/// <param name="Incomplete">The tests that are not reported as completed in this drive cycle. Can contain tests that are not enabled or not supported.</param>
public readonly record struct DriveCycleMonitorStatus(bool CompressionIgnition, ReadinessTests Enabled, ReadinessTests Incomplete);