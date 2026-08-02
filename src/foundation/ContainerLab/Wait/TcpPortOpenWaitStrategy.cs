// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Readiness check that succeeds as soon as a raw TCP connection to the node's published endpoint is accepted.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a weaker signal than it looks.</b> This library's own early Docker spike research found that Docker's port-forwarding proxy (<c>docker-proxy</c>) can
/// accept a TCP connect and complete the handshake before the process actually listening on the container side exists yet, or even when nothing ever ends up
/// listening behind the published port at all — the proxy itself is what answers, not the application inside the node. A node reported "ready" by this
/// strategy may therefore not yet be able to do anything useful with the connection.
/// </para>
/// <para>
/// Use this strategy only for genuinely protocol-agnostic targets, where "a socket accepted the connection" is itself the only thing worth knowing. For any
/// node reachable over SSH — which is most containerlab nodes worth testing against — <see cref="SshBannerWaitStrategy"/> is the recommended default instead:
/// it waits for a real application-level signal (the SSH identification string) rather than the mere existence of an open socket.
/// </para>
/// </remarks>
/// <seealso cref="SshBannerWaitStrategy"/>
/// <seealso cref="IContainerLabWaitStrategy"/>
public sealed class TcpPortOpenWaitStrategy : IContainerLabWaitStrategy
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoint"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Opens a new <see cref="TcpClient"/> for every call and disposes it before returning, whether or not the connection succeeded. A connection refused or
	/// reset by the remote host is reported as not-ready (<see langword="false"/>) rather than as a thrown exception, so a caller that polls this method in a
	/// loop (for example <see cref="ContainerLabWaitStrategyExtensions.WaitUntilReadyAsync"/>) does not need its own try/catch around each attempt.
	/// </para>
	/// </remarks>
	public async Task<bool> IsReadyAsync(ContainerLabNodeEndpoint endpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(endpoint);

		using TcpClient client = new();
		try
		{
			await client.ConnectAsync(endpoint.Host, endpoint.Port, cancellationToken).ConfigureAwait(false);
			return client.Connected;
		}
		catch (SocketException)
		{
			return false;
		}
	}
}
