// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// The forwarding of one connection: what may be connected to or listened on is decided here, names are resolved here and
/// the sockets belong here.
/// </summary>
/// <remarks>
/// <para>
/// The protocol side decodes what the client sent and passes it on. The key restrictions and then the forwarding policies
/// judge it, and a connector gets the address that was judged.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2; RFC 4819 section 4.1.
/// </para>
/// </remarks>
internal interface ISshServerForwardingAuthority
{
	/// <summary>Connects to the target of a forwarding channel, when that is allowed.</summary>
	/// <param name="connection">The connection that asks.</param>
	/// <param name="channelType">The type of channel the client opens, which names the forwarding.</param>
	/// <param name="open">The target and the originator as the client named them.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the stream of the target.</returns>
	/// <exception cref="SshChannelOpenException">Thrown when the forwarding is refused or the target cannot be connected.</exception>
	ValueTask<SshAuthorityStreamId> ConnectAsync(
		ISshConnection connection,
		string channelType,
		SshForwardingOpen open,
		CancellationToken cancellationToken = default);

	/// <summary>Listens for the client, when that is allowed. Nothing is accepted until <see cref="StartAccepting"/>.</summary>
	/// <param name="connection">The connection that asks.</param>
	/// <param name="protocolName">The name of the forwarding.</param>
	/// <param name="requested">The place as the client named it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the listener, or <see langword="null"/> when refused.</returns>
	ValueTask<SshAuthorityListener?> ListenAsync(
		ISshConnection connection,
		string protocolName,
		SshForwardingEndpoint requested,
		CancellationToken cancellationToken = default);

	/// <summary>Accepts what connects to a listener until it is cancelled.</summary>
	/// <param name="listener">What <see cref="ListenAsync"/> gave.</param>
	/// <param name="carry">
	/// What opens a channel to the client for a stream and copies both ways, told the place, the originator, the stream and
	/// a token that ends with the connection.
	/// </param>
	void StartAccepting(
		SshAuthorityListener listener,
		Func<SshForwardingOpen, SshAuthorityStreamId, CancellationToken, Task> carry);

	/// <summary>Stops listening at the client's request.</summary>
	/// <param name="protocolName">The name of the forwarding.</param>
	/// <param name="binding">The place as the client names it.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when nothing listened there.</returns>
	ValueTask<bool> CancelListenAsync(string protocolName, SshForwardingEndpoint binding);

	/// <summary>Gets what closes the listeners of the connection when disposed.</summary>
	/// <value>The listeners; disposing it again does nothing.</value>
	IAsyncDisposable Listeners { get; }
}

/// <summary>One listener of a connection.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
/// <param name="Id">The number the authority issued.</param>
/// <param name="ProtocolName">The name of the forwarding.</param>
/// <param name="Binding">The place listened on, with the port that was taken.</param>
internal sealed record SshAuthorityListener(uint Id, string ProtocolName, SshForwardingEndpoint Binding);
