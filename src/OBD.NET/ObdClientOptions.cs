using System;
using System.Collections.Generic;
using OBD.NET.Commands;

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
            CheckTimeout(value);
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
            CheckTimeout(value);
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

    #endregion

    #region Methods

    private static void CheckTimeout(TimeSpan value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, TimeSpan.FromDays(1));
    }

    #endregion
}