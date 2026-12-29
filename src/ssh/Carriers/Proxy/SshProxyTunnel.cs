// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>A tunnel through a proxy: the carrier to the proxy, once the proxy carries it on to the server.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="proxy">The carrier to the proxy, which the tunnel owns.</param>
/// <param name="target">The server, which is the remote end of the tunnel and not the proxy.</param>
internal sealed class SshProxyTunnel(ISshCarrier proxy, EndPoint target) : ISshCarrier
{
	public Stream Stream => proxy.Stream;

	public EndPoint? RemoteEndPoint => target;

	public EndPoint? LocalEndPoint => proxy.LocalEndPoint;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => proxy.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => proxy.DisposeAsync();
}
