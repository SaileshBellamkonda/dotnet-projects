// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The one seam between a session and its carrier: it yields the duplex stream that the NETCONF messages travel on.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6242 section 4 and RFC 7589 section 3 (the framing needs a reliable, ordered stream).</para>
/// <para>The session owns the stream and disposes it.</para>
/// </remarks>
internal interface INetConfConnector
{
	/// <summary>Opens the stream to a device.</summary>
	/// <param name="context">The endpoint, the credentials and the time limit of the connect.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the duplex stream.</returns>
	ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default);
}
