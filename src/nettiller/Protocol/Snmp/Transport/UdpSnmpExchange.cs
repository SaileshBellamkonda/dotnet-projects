// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Transport;

/// <summary>The exchange over a UDP socket of its own, connected to the agent.</summary>
internal sealed class UdpSnmpExchange : ISnmpExchange
{
	/// <summary>Initializes an exchange with the agent.</summary>
	/// <param name="agent">The address and port of the agent.</param>
	/// <param name="requestTimeout">How long one transmission waits for its answer.</param>
	/// <param name="limits">The bounds, of which the receive limit applies here.</param>
	/// <param name="timeProvider">The clock of the timeouts.</param>
	/// <param name="leaseLost">Cancelled when the lease of the exchange is lost.</param>
	public UdpSnmpExchange(IPEndPoint agent, TimeSpan requestTimeout, SnmpLimits limits, TimeProvider timeProvider, CancellationToken leaseLost = default) => throw new NotImplementedException();

	/// <summary>Gets the local address of the socket.</summary>
	public IPEndPoint LocalEndPoint { get; } = new(IPAddress.None, 0);

	/// <summary>Gets the number of datagrams that were received and dropped.</summary>
	public long DatagramsDropped { get; }

	/// <inheritdoc/>
	public Task<ReadOnlyMemory<byte>> ExchangeAsync(
		Func<int, ReadOnlyMemory<byte>> request, Func<ReadOnlyMemory<byte>, IReadOnlyList<int>, bool> matcher, int retries, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
