// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// The transport layer of one connection, client or server: identification, key exchange and re-exchange, packets and
/// the transport messages.
/// </summary>
/// <remarks>
/// <para>
/// The transport reads the carrier on its own, so it answers re-exchanges and transport messages whether or not a caller
/// is receiving. It handles those itself and hands the messages of the layers above to <see cref="ReceiveAsync"/>. While
/// a key exchange runs, sends of those layers wait, up to a bound on the queued data.
/// </para>
/// <para>
/// User authentication is not part of the transport. <c>Ssh.Client</c> and <c>Ssh.Server</c> run it here, with
/// <see cref="RequestServiceAsync"/> or <see cref="AcceptServiceAsync"/>, <see cref="SendAsync"/> and
/// <see cref="ReceiveAsync"/>, and then start an <c>SshConnection</c> with the authenticated user's name.
/// </para>
/// <para>
/// A violation by the peer disconnects with the matching reason; the pending and later calls then throw
/// <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 4 to 11; RFC 8308 sections 2 and 3; draft-ietf-sshm-strict-kex-03 section 3.
/// </para>
/// </remarks>
public sealed class SshTransport : IAsyncDisposable
{
	private SshTransport() => throw new NotImplementedException();

	/// <summary>Gets a value indicating whether this side is the server.</summary>
	/// <value><see langword="true"/> for an accepted connection.</value>
	public bool IsServer { get; }

	/// <summary>Gets the session identifier: the exchange hash of the first key exchange.</summary>
	/// <value>It stays the same for the connection.</value>
	public ReadOnlyMemory<byte> SessionId { get; }

	/// <summary>Gets what the method of the first key exchange kept, for an authentication method.</summary>
	/// <value>
	/// <see cref="SshKeyExchangeResult.KeyExchangeState"/> of that exchange, which the transport disposes with itself;
	/// <see langword="null"/> when it kept nothing.
	/// </value>
	public IDisposable? KeyExchangeState { get; }

	/// <summary>Gets the algorithms of the latest key exchange.</summary>
	/// <value>They can change with a re-exchange.</value>
	public SshNegotiatedAlgorithms? Algorithms { get; }

	/// <summary>Gets what the keys in use protect, which a method that sends a secret checks first.</summary>
	/// <value>
	/// Confidentiality when the ciphers of both directions encrypt, integrity when every packet of both is
	/// authenticated, and server authentication on a client once its verifier accepted the host key. It can change with a
	/// re-exchange.
	/// </value>
	public SshTransportProtections Protection { get; }

	/// <summary>Gets the peer's identification.</summary>
	/// <value>As the peer sent it.</value>
	public SshIdentification? PeerIdentification { get; }

	/// <summary>Gets the extensions the peer sent.</summary>
	/// <value>Those of its latest EXT_INFO; empty when it sent none.</value>
	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; } = ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty;

	/// <summary>Gets a value indicating whether strict key exchange is in force.</summary>
	/// <value>Fixed by the first key exchange.</value>
	[Experimental("GBSSH002", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/strict-key-exchange.html")]
	public bool IsStrictKeyExchange { get; }

	/// <summary>Gets the number of bytes held for the layers above and not taken yet, in both directions.</summary>
	/// <value>Zero when everything received was taken and everything queued was sent.</value>
	public long BufferedBytes { get; }

	/// <summary>Gets a task that completes when the connection has ended.</summary>
	/// <value>It never faults; the reason is on the exceptions of the calls.</value>
	public Task Closed { get; } = Task.CompletedTask;

	/// <summary>Runs the client side on a carrier: the identification exchange and the first key exchange.</summary>
	/// <param name="carrier">The connected carrier; the transport owns it, also when the call fails.</param>
	/// <param name="options">The options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connected transport.</returns>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public static ValueTask<SshTransport> ConnectAsync(ISshCarrier carrier, SshClientTransportOptions options, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Runs the server side on a carrier: the identification exchange and the first key exchange.</summary>
	/// <param name="carrier">The accepted carrier; the transport owns it, also when the call fails.</param>
	/// <param name="options">The options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connected transport.</returns>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public static ValueTask<SshTransport> AcceptAsync(ISshCarrier carrier, SshServerTransportOptions options, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Sends a message of a layer above the transport.</summary>
	/// <param name="message">The message; its body is read before the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Waits for the next message of a layer above the transport.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message; its body stays valid until the next call.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Asks the server for a service. For the client.</summary>
	/// <param name="serviceName">The service.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the server accepted it.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public ValueTask RequestServiceAsync(string serviceName, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Waits for the client's service request and accepts it, or disconnects. For the server.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the accepted service.</returns>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection has ended, also because the service is not provided or not permitted.
	/// </exception>
	public ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Exchanges the keys again. A call during an exchange joins it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the new keys are in use in both directions.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Sends SSH_MSG_DISCONNECT and closes. Nothing queued is sent after it.</summary>
	/// <param name="reason">The reason.</param>
	/// <param name="description">The description, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection is closed.</returns>
	public ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
