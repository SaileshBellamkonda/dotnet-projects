// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Listens on a server for the connections of X programs.
/// </summary>
/// <remarks>
/// <para>
/// A binding names a loopback address and the TCP port of a display, which is 6000 plus the display number.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public sealed class SshX11ListenerFactory : ISshForwardingListenerFactory
{
	/// <summary>The protocol name under which the listener factory is registered and policies are asked.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const string PROTOCOL_NAME = "x11";

	/// <summary>Initializes a new instance of the <see cref="SshX11ListenerFactory"/> class.</summary>
	/// <param name="options">The settings.</param>
	public SshX11ListenerFactory(SshX11ForwardingOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string ProtocolName => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
