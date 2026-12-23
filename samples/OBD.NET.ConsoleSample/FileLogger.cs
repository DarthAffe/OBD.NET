using System;
using System.IO;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace OBD.NET.ConsoleSample;

/// <summary>
/// Writes everything to a file, including the data that is sent and received. Apps usually use the logging they already have instead.
/// </summary>
internal sealed class FileLogger : ILogger, IDisposable
{
    #region Properties & Fields

    private readonly StreamWriter _writer;

    // The library logs from several threads.
    private readonly Lock _lock = new();

    #endregion

    #region Constructors

    public FileLogger(string path)
    {
        this._writer = new StreamWriter(path, append: true) { AutoFlush = true };
    }

    #endregion

    #region Methods

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {logLevel,-11} {formatter(state, exception)}";
        if (exception != null)
            text += Environment.NewLine + exception;

        lock (_lock)
            _writer.WriteLine(text);
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public void Dispose() => _writer.Dispose();

    #endregion
}