using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Protocol;

/// <summary>
/// Passes the lines of an adapter that sends without being asked from the read loop to a single reader.
/// </summary>
internal sealed class LineQueue
{
    #region Constants

    /// <summary>
    /// How many lines can wait for the reader. On a busy bus this is enough for a few seconds.
    /// </summary>
    public const int MaximumCount = 10_000;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly Queue<Line> _lines = [];
    private readonly List<byte> _current = [];
    private TaskCompletionSource? _signal;
    private Exception? _error;
    private bool _isCompleted;
    private bool _hasGap;

    #endregion

    #region Methods

    /// <summary>
    /// Adds the next character. Empty lines are left out. If the reader is too slow, new lines are dropped.
    /// </summary>
    public void Add(byte value)
    {
        lock (_lock)
        {
            if (value is not ((byte)'\r' or (byte)'\n'))
                _current.Add(value);
            else
                EndLine();
        }
    }

    /// <summary>
    /// Tells the reader that there are no more lines.
    /// </summary>
    public void Complete() => Complete(null);

    /// <summary>
    /// Tells the reader that there are no more lines because of an error.
    /// </summary>
    public void Fail(Exception error) => Complete(error);

    private void Complete(Exception? error)
    {
        lock (_lock)
        {
            EndLine();
            _error = error;
            _isCompleted = true;
            _signal?.TrySetResult();
        }
    }

    private void EndLine()
    {
        if (_current.Count == 0)
            return;

        if (_lines.Count < MaximumCount)
        {
            _lines.Enqueue(new Line(_current.ToArray(), _hasGap));
            _hasGap = false;
            _signal?.TrySetResult();
        }
        else
            _hasGap = true;

        _current.Clear();
    }

    /// <summary>
    /// Waits for the next line.
    /// </summary>
    /// <param name="isAsync"><c>false</c> to block. The task is always completed then.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The line, or <c>null</c> if there are no more.</returns>
    public async ValueTask<Line?> ReadAsync(bool isAsync, CancellationToken cancellationToken)
    {
        while (true)
        {
            // Otherwise it would be impossible to stop while there are always new lines.
            cancellationToken.ThrowIfCancellationRequested();

            Task signal;
            lock (_lock)
            {
                if (_lines.TryDequeue(out Line line))
                    return line;

                if (_error != null)
                    throw _error;

                if (_isCompleted)
                    return null;

                _signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                signal = _signal.Task;
            }

            if (isAsync)
                await signal.WaitAsync(cancellationToken).ConfigureAwait(false);
            else
                signal.Wait(cancellationToken);
        }
    }

    #endregion

    #region Classes

    /// <summary>
    /// A line without its end.
    /// </summary>
    /// <param name="Text">The characters.</param>
    /// <param name="FollowsGap">Tells whether lines before this one were dropped.</param>
    public readonly record struct Line(byte[] Text, bool FollowsGap);

    #endregion
}