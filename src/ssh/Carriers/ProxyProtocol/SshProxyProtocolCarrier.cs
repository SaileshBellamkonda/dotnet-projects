// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// The relay's connection under the addresses its header gave.
/// </summary>
/// <remarks>
/// <para>
/// Specification: the PROXY protocol, <see href="https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt"/>
/// section 2.
/// </para>
/// </remarks>
internal sealed class SshProxyProtocolCarrier(ISshCarrier inner, EndPoint remoteEndPoint, EndPoint localEndPoint) : ISshCarrier
{
	public Stream Stream => inner.Stream;

	public EndPoint? RemoteEndPoint => remoteEndPoint;

	public EndPoint? LocalEndPoint => localEndPoint;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => inner.DisposeAsync();
}
