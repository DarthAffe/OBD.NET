using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using OBD.NET.Commands;
using OBD.NET.Logging;

namespace OBD.NET;

/// <summary>
/// Contains the settings of an <see cref="ObdClient"/>.
/// </summary>
/// <example>
/// <code>
/// ObdClientOptions options = new() { Pids = [.. Pids.All, MyPids.Sensor] };
/// </code>
/// </example>
public sealed class ObdClientOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets the protocol of the car. By default the adapter searches for it. Choose one if this fails or to connect faster.
    /// </summary>
    public ObdProtocol Protocol
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
                throw new ArgumentOutOfRangeException(nameof(value), value, "The protocol is unknown.");

            field = value;
        }
    }

    /// <summary>
    /// Gets how long a request may take before it fails with <see cref="ObdError.Timeout"/>. The default is 10 seconds, because a busy car is allowed to answer late.
    /// This is only reached if the adapter stops responding. If the car doesn't answer, the adapter reports that much earlier.
    /// </summary>
    public TimeSpan RequestTimeout
    {
        get;
        init
        {
            CheckTimeout(value, nameof(value));
            field = value;
        }
    } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets how long the adapter may take to find the car while connecting. The default is 30 seconds, because trying all protocols is slow.
    /// </summary>
    public TimeSpan SearchTimeout
    {
        get;
        init
        {
            CheckTimeout(value, nameof(value));
            field = value;
        }
    } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets the PIDs that are used by <see cref="ObdClient.GetSupportedPids"/>. If a number is used more than once, the last one counts. The default is <see cref="Pids.All"/>.
    /// It is not necessary to add own PIDs just to query them.
    /// </summary>
    public IReadOnlyList<Pid> Pids
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = Commands.Pids.All;

    /// <summary>
    /// Gets a value indicating whether <see cref="ObdClient.ClearTroubleCodes"/> can be used. The default is <c>false</c>, so that nothing can be erased by mistake.
    /// </summary>
    /// <remarks>
    /// This only allows this one method. Own commands are still limited to services that read data.
    /// </remarks>
    public bool AllowClearTroubleCodes { get; init; }

    /// <summary>
    /// Gets a value indicating whether own commands can use all services and <see cref="ObdClient.SendRawCommand"/> can be used. The default is <c>false</c>, so that only services that read data are possible.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This turns off the protection against commands that change something. They can move parts of the car, erase or overwrite data, or stop an ECU from working, and raw commands can also change the adapter permanently.
    /// Only use this if you know exactly what a command does, never while driving, and never with text from an unknown source.
    /// </para>
    /// <para>
    /// Without an <see cref="EcuAddress"/> a command reaches all ECUs that are responsible for emissions. Commands with a service that is not known to only read data are never repeated automatically.
    /// If one fails or is cancelled, the car could have executed it anyway.
    /// </para>
    /// <para>
    /// <see cref="ObdClient.ClearTroubleCodes"/> has its own option, <see cref="AllowClearTroubleCodes"/>.
    /// </para>
    /// </remarks>
    public bool AllowUnrestrictedCommands { get; init; }

    /// <summary>
    /// Gets the logger that shows what the client does, or <c>null</c> to log nothing, which is the default.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The connection, the protocol and clearing trouble codes are logged as <see cref="LogLevel.Information"/>, timeouts and restarts as <see cref="LogLevel.Warning"/>, a lost connection as <see cref="LogLevel.Error"/>
    /// and all commands as <see cref="LogLevel.Debug"/>.
    /// </para>
    /// <para>
    /// <see cref="LogLevel.Trace"/> contains everything that is sent and received. This can include the vehicle identification number (VIN), so be careful with sharing such a log.
    /// </para>
    /// <para>
    /// The logger is called from several threads, also while other threads are waiting for an answer. It must not wait for the UI thread.
    /// </para>
    /// </remarks>
    public ILogger? Logger { get; init; }

    /// <summary>
    /// Gets the clock. Tests use this to let time pass.
    /// </summary>
    internal TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the metrics. Tests use their own ones, so that they don't see what other tests do.
    /// </summary>
    internal ObdMetrics Metrics { get; init; } = ObdMetrics.Default;

    #endregion

    #region Methods

    internal static void CheckTimeout(TimeSpan value, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero, parameterName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, TimeSpan.FromDays(1), parameterName);
    }

    #endregion
}