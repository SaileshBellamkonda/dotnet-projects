// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// An established connection, as both sides see it: what was agreed, and the means to open channels and send global
/// requests.
/// </summary>
/// <remarks>
/// <para>
/// All members are safe to call from several threads at once. Once the connection has ended, pending and later calls
/// fail with <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 4 and 5; RFC 8308 section 2.
/// </para>
/// </remarks>
public interface ISshConnection
{
	/// <summary>Gets a value that indicates which side this is.</summary>
	/// <value><see langword="true"/> on the server.</value>
	bool IsServer { get; }

	/// <summary>Gets the name of the authenticated user.</summary>
	/// <value><see langword="null"/> until user authentication has succeeded.</value>
	string? UserName { get; }

	/// <summary>Gets the algorithms in use.</summary>
	/// <value>Those of the latest key exchange.</value>
	SshNegotiatedAlgorithms Algorithms { get; }

	/// <summary>Gets the extensions the peer sent.</summary>
	/// <value>
	/// Name and value of the latest extension information message, unknown names included; empty when the peer sent
	/// none. The values are untrusted.
	/// </value>
	IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; }

	/// <summary>Gets a task that completes when the connection has ended.</summary>
	/// <value>It does not fail; the reason is carried by the failures of calls on the connection.</value>
	Task Closed { get; }

	/// <summary>Opens a channel.</summary>
	/// <param name="channelType">A registered channel type name or <c>name@domain</c>.</param>
	/// <param name="options">The settings of the channel, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the open channel, which the caller owns and disposes.
	/// </returns>
	/// <exception cref="SshChannelOpenException">Thrown when the peer or a local limit refuses the channel.</exception>
	ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Sends a global request.</summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling stops the wait;
	/// the request can still be carried out.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the peer's reply. Without <see cref="SshRequest.WantReply"/> it
	/// completes once the request is accepted for sending, with success and no data.
	/// </returns>
	ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default);
}
