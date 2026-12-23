using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OBD.NET.Commands;
using OBD.NET.Protocol;

namespace OBD.NET;

public sealed partial class ObdClient
{
    #region Methods - Vehicle information

    /// <summary>
    /// Reads the vehicle identification number (VIN) and blocks until the car has answered. The other information is available with the commands of <see cref="VehicleInformation"/>.
    /// </summary>
    /// <remarks>
    /// The VIN identifies a single car and therefore often its owner, so treat it as personal data. It is returned as the car has sent it and not checked.
    /// Many older cars can't tell it, which leads to an <see cref="ObdError.NoData"/> or <see cref="ObdError.Rejected"/>.
    /// </remarks>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The VIN of the first ECU that knows it. It is empty if the car has answered, but contains no VIN.</returns>
    /// <exception cref="ObdException">There is no usable answer.</exception>
    /// <exception cref="ObjectDisposedException">The client is disposed.</exception>
    /// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was cancelled.</exception>
    public string ReadVin(CancellationToken cancellationToken = default) => GetResult(ReadVinAsync(false, cancellationToken));

    /// <summary>
    /// Reads the vehicle identification number (VIN) without blocking. The other information is available with the commands of <see cref="VehicleInformation"/>.
    /// </summary>
    /// <inheritdoc cref="ReadVin"/>
    public Task<string> ReadVinAsync(CancellationToken cancellationToken = default) => ReadVinAsync(true, cancellationToken).AsTask();

    private ValueTask<string> ReadVinAsync(bool isAsync, CancellationToken cancellationToken)
        => MeasureAsync(nameof(ReadVin), Stopwatch.GetTimestamp(), RequestVinAsync(isAsync, cancellationToken));

    private async ValueTask<string> RequestVinAsync(bool isAsync, CancellationToken cancellationToken)
    {
        ObdCommand<string> command = VehicleInformation.Vin;
        IReadOnlyList<EcuMessage> answers = await RequestAsync(command, isAsync, cancellationToken).ConfigureAwait(false);
        return answers.OrderBy(x => x.Ecu).Select(x => Decode<string>(x, command, command, default, _logger).Value).FirstOrDefault(x => x.Length > 0, string.Empty);
    }

    #endregion
}