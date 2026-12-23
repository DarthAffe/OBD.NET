using System;
using Microsoft.Extensions.Logging;

namespace OBD.NET.Logging;

/// <summary>
/// Passes everything on to the logger of the app, but ignores its errors.
/// </summary>
/// <remarks>
/// The session also logs from its own threads, where an exception would end the whole app. A broken logger is no reason to lose the connection either.
/// </remarks>
/// <param name="logger">The logger of the app, or <c>null</c> if there is none.</param>
internal sealed class ProtectedLogger(ILogger? logger) : ILogger
{
    #region Methods

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel)
    {
        try
        {
            return logger?.IsEnabled(logLevel) ?? false;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        try
        {
            logger?.Log(logLevel, eventId, state, exception, formatter);
        }
        catch
        {
            // See above.
        }
    }

    #endregion
}