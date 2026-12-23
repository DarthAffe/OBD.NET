using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace OBD.NET.Connections;

/// <summary>
/// Describes how to reach an adapter. Derive from this class to support another kind of connection.
/// </summary>
/// <remarks>
/// A connection only holds what is needed to open it, such as the name of a port. Everything that has to be closed again belongs to the stream it returns.
/// </remarks>
/// <example>
/// <code>
/// public sealed class NetworkConnection(string host, int port) : ObdConnection
/// {
///     public override string Name => $"{host}:{port}";
///
///     protected override Stream Open() => new TcpClient(host, port).GetStream();
/// }
/// </code>
/// </example>
public abstract class ObdConnection
{
    #region Properties & Fields

    /// <summary>
    /// Gets a name that tells the user which adapter is meant, for example the name of the port. It is used in logs and error messages.
    /// </summary>
    public abstract string Name { get; }

    #endregion

    #region Methods

    /// <summary>
    /// Connects to the adapter and returns the stream to talk to it.
    /// </summary>
    /// <remarks>
    /// The stream has to work like this:
    /// <list type="bullet">
    /// <item><description><see cref="Stream.Read(Span{byte})"/> waits until there is at least one byte and then returns what is there. It does not time out. It is called on a thread of its own.</description></item>
    /// <item><description>Reading returns 0 or throws once the connection is lost.</description></item>
    /// <item><description>Writing is possible while another thread is reading. The bytes are sent right away or at the latest when the stream is flushed.</description></item>
    /// <item><description>Disposing closes the connection and ends a read or write that is still waiting.</description></item>
    /// </list>
    /// Every call has to return a new stream, so that the adapter can be reached again after the connection was lost.
    /// If the adapter does not answer, the method has to give up after a reasonable time.
    /// </remarks>
    /// <returns>The stream. The caller disposes it.</returns>
    /// <exception cref="Exception">The adapter can't be reached. The type depends on the kind of connection.</exception>
    protected internal abstract Stream Open();

    /// <summary>
    /// Connects to the adapter without blocking the caller and returns the stream to talk to it.
    /// </summary>
    /// <remarks>
    /// By default this runs <see cref="Open"/> on another thread. Override it if the connection can be opened asynchronously.
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting for the connection.</param>
    /// <returns>The stream, as described for <see cref="Open"/>. The caller disposes it.</returns>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="Exception">The adapter can't be reached. The type depends on the kind of connection.</exception>
    protected internal virtual async ValueTask<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Task<Stream> opening = Task.Run(Open, CancellationToken.None);
        try
        {
            return await opening.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Open can't be interrupted. Without this, a connection that is established later would stay open and block the port.
            _ = CloseOnceOpenedAsync(opening);
            throw;
        }
    }

    private static async Task CloseOnceOpenedAsync(Task<Stream> opening)
    {
        try
        {
            Stream stream = await opening.ConfigureAwait(false);
            await stream.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // The caller has already stopped waiting, so there is nobody left to tell.
        }
    }

    #endregion
}