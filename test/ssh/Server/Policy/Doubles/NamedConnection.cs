// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>A connection that only says who is on it, for asking a policy directly.</summary>
internal sealed class NamedConnection(string? userName) : ISshConnection
{
	public bool IsServer => true;

	public string? UserName => userName;

	public ReadOnlyMemory<byte> SessionId => default;

	public SshNegotiatedAlgorithms Algorithms => throw new NotSupportedException();

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => throw new NotSupportedException();

	public Task Closed => Task.CompletedTask;

	public ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default) =>
		ValueTask.CompletedTask;

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
