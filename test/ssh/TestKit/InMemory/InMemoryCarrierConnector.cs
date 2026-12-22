// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Threading.Channels;

namespace GoldBull.Ssh.TestKit.InMemory;

/// <summary>
/// A carrier connector that opens no socket: each connect makes an in-memory pair and hands the far end to the test.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class InMemoryCarrierConnector : ISshCarrierConnector
{
	private readonly Channel<InMemoryCarrier> _accepted = Channel.CreateUnbounded<InMemoryCarrier>();

	/// <summary>Gets the clock of the delays on the pairs this connector makes.</summary>
	/// <value>The system clock by default.</value>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets what sets up the faults of a new pair before either end is handed out.</summary>
	/// <value>Given the client end and the server end; <see langword="null"/> sets up nothing.</value>
	public Action<InMemoryCarrier, InMemoryCarrier>? Configure { get; init; }

	/// <inheritdoc/>
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled<ISshCarrier>(cancellationToken);
		}

		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(TimeProvider, serverEndPoint: target);
		Configure?.Invoke(client, server);

		if (!_accepted.Writer.TryWrite(server))
		{
			throw new InvalidOperationException("The server end could not be queued.");
		}

		return ValueTask.FromResult<ISshCarrier>(client);
	}

	/// <summary>Waits for the server end of the next connect.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the server end, which the caller owns.</returns>
	public ValueTask<InMemoryCarrier> AcceptAsync(CancellationToken cancellationToken = default) => _accepted.Reader.ReadAsync(cancellationToken);
}
