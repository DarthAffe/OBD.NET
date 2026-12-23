using System;

namespace OBD.NET;

/// <summary>
/// The exception that is thrown when the adapter or the car could not answer a request.
/// </summary>
/// <param name="error">The reason.</param>
/// <param name="message">A description of what happened.</param>
/// <param name="response">The text the adapter has sent, if there is any.</param>
/// <param name="innerException">The exception that caused this one, if there is one.</param>
public sealed class ObdException(ObdError error, string message, string? response = null, Exception? innerException = null)
    : Exception(message, innerException)
{
    #region Properties & Fields

    /// <summary>
    /// Gets the reason.
    /// </summary>
    public ObdError Error { get; } = error;

    /// <summary>
    /// Gets the unchanged text the adapter has sent, or <c>null</c> if there is none. After a timeout this is the part that had arrived until then.
    /// </summary>
    public string? Response { get; } = response;

    #endregion
}