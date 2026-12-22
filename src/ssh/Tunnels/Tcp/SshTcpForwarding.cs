// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// A local or remote TCP forwarding that is in place.
/// </summary>
/// <remarks>
/// <para>
/// It ends when it is disposed or when its connection ends, and either closes its listener. Disposing a remote
/// forwarding sends <c>cancel-tcpip-forward</c> and waits for the answer; until then the server can still open channels
/// for it, and they are accepted. Channels that are open stay open.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
public sealed class SshTcpForwarding : IAsyncDisposable
{
	internal SshTcpForwarding()
	{
	}

	/// <summary>Gets the place that is listened on.</summary>
	/// <value>
	/// On this side for a local forwarding and on the server for a remote one. It names the port that was taken when
	/// port 0 was asked for.
	/// </value>
	public SshForwardingEndpoint Binding => throw new NotImplementedException();

	/// <summary>Gets the place that connections are forwarded to.</summary>
	/// <value>Reached by the server for a local forwarding and by this side for a remote one.</value>
	public SshForwardingEndpoint Target => throw new NotImplementedException();

	/// <summary>Gets a task that completes when the forwarding has ended and its listener is closed.</summary>
	/// <value>It does not fail.</value>
	public Task Closed => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
