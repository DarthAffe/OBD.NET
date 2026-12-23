using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Protocol;

/// <summary>
/// Lets one caller after the other use the adapter, in the order in which they have asked.
/// </summary>
/// <remarks>
/// A <see cref="SemaphoreSlim"/> doesn't guarantee this order. Someone who asks for values all the time could then keep everybody else waiting.
/// </remarks>
internal sealed class TurnQueue
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly LinkedList<TaskCompletionSource> _waiting = [];
    private bool _isTaken;

    #endregion

    #region Methods

    /// <summary>
    /// Blocks until it is the turn of the caller, who then has to call <see cref="Exit"/> at the end.
    /// </summary>
    /// <param name="timeout">How long to wait, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns><c>false</c> if it took too long.</returns>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public bool Enter(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Join() is not { } turn)
            return true;

        try
        {
            turn.Task.Wait(timeout, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Handled below, because it could be the turn of the caller anyway.
        }

        return IsTurn(turn, cancellationToken);
    }

    /// <summary>
    /// Waits without blocking until it is the turn of the caller, who then has to call <see cref="Exit"/> at the end.
    /// </summary>
    /// <inheritdoc cref="Enter"/>
    public async ValueTask<bool> EnterAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Join() is not { } turn)
            return true;

        await turn.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return IsTurn(turn, cancellationToken);
    }

    /// <summary>
    /// Ends the turn of the caller. The one who has waited the longest is next.
    /// </summary>
    public void Exit()
    {
        lock (_lock)
        {
            if (_waiting.First is { } next)
            {
                _waiting.RemoveFirst();
                next.Value.SetResult();
            }
            else
                _isTaken = false;
        }
    }

    // Returns null if nobody else is there.
    private TaskCompletionSource? Join()
    {
        lock (_lock)
        {
            if (!_isTaken)
            {
                _isTaken = true;
                return null;
            }

            TaskCompletionSource turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.AddLast(turn);
            return turn;
        }
    }

    // Leaves the queue if the caller has stopped waiting before its turn.
    private bool IsTurn(TaskCompletionSource turn, CancellationToken cancellationToken)
    {
        lock (_lock)
            if (!_waiting.Remove(turn))
                return true;

        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    #endregion
}