// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// A local SOCKS5 endpoint that forwards through a connection.
/// </summary>
/// <remarks>
/// <para>
/// It ends when it is disposed or when its connection ends, and either closes its listener.
/// </para>
/// <para>
/// Specification: RFC 1928 sections 3 to 6; RFC 4254 section 7.2.
/// </para>
/// </remarks>
public sealed class SshSocks5Forwarding : IAsyncDisposable
{
	internal SshSocks5Forwarding()
	{
	}

	/// <summary>Gets the place the endpoint listens on.</summary>
	/// <value>It names the port that was taken when port 0 was asked for.</value>
	public SshForwardingEndpoint Binding => throw new NotImplementedException();

	/// <summary>Gets a task that completes when the endpoint has ended and its listener is closed.</summary>
	/// <value>It does not fail.</value>
	public Task Closed => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
