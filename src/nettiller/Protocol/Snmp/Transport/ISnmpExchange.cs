// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Transport;

/// <summary>Sends a request datagram to one agent and waits for the datagram that answers it. It knows nothing of messages and PDUs.</summary>
internal interface ISnmpExchange : IAsyncDisposable
{
	/// <summary>Sends a request and returns its answer, sending it again when no answer comes in time.</summary>
	/// <param name="request">Encodes one transmission with the request identifier it is given. Every transmission gets an identifier of its own.</param>
	/// <param name="matcher">
	/// Tells whether a datagram answers the operation; it gets the identifiers of all transmissions so far, as a late answer to an earlier one counts. The datagram is a view of the receive buffer, which the next
	/// one overwrites, so the matcher keeps neither it nor a slice of it. An <see cref="SnmpDecodeException"/> it throws drops the datagram; any other exception ends the operation with it.
	/// </param>
	/// <param name="retries">How often the request is sent again, 0 to 5.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answering datagram.</returns>
	/// <remarks>The timeout of a transmission is running before its datagram leaves. A datagram the matcher refuses is counted and dropped. Operations may run at the same time.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> or <paramref name="matcher"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="retries"/> is out of range.</exception>
	/// <exception cref="OperationCanceledException">The operation was cancelled, or the lease was lost.</exception>
	/// <exception cref="ObjectDisposedException">The exchange was disposed.</exception>
	/// <exception cref="DeviceReadTimeoutException">No transmission was answered in time. A datagram over the receive limit is dropped, and the message says so.</exception>
	/// <exception cref="DeviceConnectionException">The network reported that the agent cannot be reached, or the socket has failed.</exception>
	Task<ReadOnlyMemory<byte>> ExchangeAsync(
		Func<int, ReadOnlyMemory<byte>> request, Func<ReadOnlyMemory<byte>, IReadOnlyList<int>, bool> matcher, int retries, CancellationToken cancellationToken = default);
}
