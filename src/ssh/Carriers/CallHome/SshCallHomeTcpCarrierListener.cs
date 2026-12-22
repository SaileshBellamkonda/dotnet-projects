// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Net;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// Takes the TCP connections of servers that call home.
/// </summary>
/// <remarks>
/// <para>
/// The ports that are registered for call home belong to other protocols, so there is no default port.
/// </para>
/// <para>
/// Specification: RFC 8071 section 3.1.
/// </para>
/// </remarks>
public sealed class SshCallHomeTcpCarrierListener : ISshCallHomeCarrierListener
{
	/// <summary>Initializes a new instance of the <see cref="SshCallHomeTcpCarrierListener"/> class and starts listening.</summary>
	/// <param name="address">The address and port to listen on; port 0 takes a free port.</param>
	public SshCallHomeTcpCarrierListener(IPEndPoint address) => throw new NotImplementedException();

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
