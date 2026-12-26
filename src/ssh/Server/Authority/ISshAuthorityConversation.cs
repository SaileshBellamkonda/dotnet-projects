// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>What the protocol side of a connection reads and writes for its authority during authentication.</summary>
/// <remarks>
/// <para>
/// It carries no session identifier and no key exchange state: the authority has its own, from the key exchange it ran.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 4 to 6; RFC 4253 section 10.
/// </para>
/// </remarks>
internal interface ISshAuthorityConversation
{
	/// <summary>Gets the address of the client as the protocol side reports it.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	EndPoint? RemoteEndPoint { get; }

	/// <summary>Gets what the keys in use protect.</summary>
	/// <value>It can change with a later key exchange.</value>
	SshTransportProtections Protection { get; }

	/// <summary>Gets the algorithms and restrictions of the connection.</summary>
	/// <value>Those of the server the connection belongs to.</value>
	ISshRegistry Registry { get; }

	/// <summary>Gets a task that completes when the connection has ended.</summary>
	/// <value>It never faults.</value>
	Task Closed { get; }

	/// <summary>Waits for the client's service request and accepts it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the name of the service.</returns>
	ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default);

	/// <summary>Sends a message to the client.</summary>
	/// <param name="message">The message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default);

	/// <summary>Waits for the client's next message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message; its body stays valid until the next call.</returns>
	ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default);

	/// <summary>Ends the connection with a reason.</summary>
	/// <param name="reason">The reason.</param>
	/// <param name="description">The description, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection is closed.</returns>
	ValueTask DisconnectAsync(SshDisconnectReason reason, string? description = null, CancellationToken cancellationToken = default);
}
