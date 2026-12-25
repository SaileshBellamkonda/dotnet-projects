// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.TestKit.Servers;

/// <summary>
/// The <c>direct-tcpip</c> of a server double: it records the target of each open and sends the bytes back, or refuses
/// with a chosen reason.
/// </summary>
public sealed class ForwardingChannelHandler : ISshChannelHandler
{
	/// <inheritdoc/>
	public string ChannelType => "direct-tcpip";

	/// <summary>Gets the host and port of every open, in the order they arrived.</summary>
	/// <value>Empty until a channel was asked for.</value>
	public ConcurrentQueue<SshForwardingEndpoint> Targets { get; } = new();

	/// <summary>Gets or sets the reason every open is refused with.</summary>
	/// <value><see langword="null"/>, the default, accepts.</value>
	public SshChannelOpenFailureReason? Refusal { get; set; }

	/// <inheritdoc/>
	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		PeerDataReader reader = new(request.Data);
		Targets.Enqueue(new SshForwardingEndpoint(reader.ReadText(), (int)reader.ReadUInt32()));

		if (Refusal is { } reason)
		{
			throw new SshChannelOpenException("The double refuses.") { FailureReason = reason };
		}

		ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		// The channel is closed when the handler completes, so it lasts as long as the echo.
		await EchoAsync(channel).ConfigureAwait(false);
	}

	private static async Task EchoAsync(ISshChannel channel)
	{
		await channel.Stream.CopyToAsync(channel.Stream).ConfigureAwait(false);
		await channel.CompleteWritesAsync().ConfigureAwait(false);
	}
}
