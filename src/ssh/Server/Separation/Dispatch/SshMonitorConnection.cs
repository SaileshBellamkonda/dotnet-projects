// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Net;

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Middleware;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

/// <summary>
/// The connection of the client as the monitor knows it, which the policies are given. The protocol runs in the network
/// process, so it opens no channel, and what it asks of the client the network process sends.
/// </summary>
/// <remarks>
/// <para>
/// The monitor does not see the extensions of the client, so there are none.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="userName">Gets the name of the logged in user.</param>
/// <param name="sessionId">Gets the session identifier of the monitor's own key exchange.</param>
/// <param name="algorithms">Gets the algorithms of the latest key exchange.</param>
/// <param name="disconnect">Tells the network process to end the connection.</param>
/// <param name="send">Sends the client a global request and gives what it answered.</param>
/// <param name="closed">Completes when the connection has ended.</param>
/// <param name="gone">Tells whether the network process serves the connection no longer.</param>
/// <param name="drop">Gives the connection up without a word to the client.</param>
/// <param name="host">What the server runs with; <see langword="null"/> asks no middleware.</param>
internal sealed class SshMonitorConnection(
	Func<string?> userName,
	Func<ReadOnlyMemory<byte>> sessionId,
	Func<SshNegotiatedAlgorithms> algorithms,
	Func<SshDisconnectReason, string, ValueTask> disconnect,
	Func<SshRequest, CancellationToken, ValueTask<SshRequestReply>> send,
	Task closed,
	Func<bool> gone,
	Func<ValueTask> drop,
	SshServerConnection? host) : ISshDroppableConnection, ISshServerMiddlewareSlot
{
	public string? ServerName => host?.Settings.ServerName;

	public EndPoint? RemoteEndPoint => host?.RemoteEndPoint;

	public EndPoint? LocalEndPoint => host?.LocalEndPoint;

	public SshMiddlewareItems Items => host?.Items ?? throw new InvalidOperationException("The monitor runs with no server.");

	public ValueTask<bool> PassAsync<TContext>(
		Func<TContext> context,
		Func<CancellationToken, ValueTask<bool>> next,
		Func<string?, CancellationToken, ValueTask> refused,
		CancellationToken cancellationToken = default)
		where TContext : SshServerContext =>
		host is null ? next(cancellationToken) : SshServerRequestPipeline.PassAsync(host, context, next, refused, cancellationToken);

	/// <inheritdoc/>
	public bool IsEnded => gone();

	/// <inheritdoc/>
	public SshDisconnect? Disconnection => null;

	/// <summary>Gets whether the connection has flow control, which the channel to the network process always has.</summary>
	public bool IsFlowControlled => true;

	/// <inheritdoc/>
	public ValueTask DropAsync() => drop();

	/// <inheritdoc/>
	public bool IsServer => true;

	/// <inheritdoc/>
	public string? UserName => userName();

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> SessionId => sessionId();

	/// <inheritdoc/>
	public SshNegotiatedAlgorithms Algorithms => algorithms();

	/// <inheritdoc/>
	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => FrozenDictionary<string, ReadOnlyMemory<byte>>.Empty;

	/// <inheritdoc/>
	public Task Closed => closed;

	/// <inheritdoc/>
	public ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The monitor opens no channel.");

	/// <inheritdoc/>
	public ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
		send(request, cancellationToken);

	/// <inheritdoc/>
	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The monitor asks for no key exchange.");

	/// <inheritdoc/>
	public ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default) =>
		// Disposing a connection that has ended, which its owner does last, sends nothing.
		closed.IsCompleted ? ValueTask.CompletedTask : disconnect(reason, description ?? "");

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => DisconnectAsync();
}
