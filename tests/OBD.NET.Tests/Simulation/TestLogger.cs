using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace OBD.NET.Tests.Simulation;

/// <summary>
/// Remembers everything that is logged.
/// </summary>
internal sealed class TestLogger(LogLevel minimumLevel) : ILogger
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly List<LogEntry> _entries = [];

    /// <summary>
    /// Gets or sets a function that is called with the name of each event, to do something at exactly this moment.
    /// </summary>
    public Action<string?>? Logged { get; set; }

    /// <summary>
    /// Gets everything that was logged so far.
    /// </summary>
    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_lock)
                return [.. _entries];
        }
    }

    /// <summary>
    /// Gets the names of all events of at least the given level.
    /// </summary>
    public string GetEvents(LogLevel level) => string.Join(' ', Entries.Where(x => x.Level >= level).Select(x => x.Event));

    #endregion

    #region Methods

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= minimumLevel;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_lock)
            _entries.Add(new LogEntry(logLevel, eventId.Name, formatter(state, exception), exception));

        Logged?.Invoke(eventId.Name);
    }

    #endregion

    #region Classes

    internal sealed record LogEntry(LogLevel Level, string? Event, string Message, Exception? Exception);

    #endregion
}