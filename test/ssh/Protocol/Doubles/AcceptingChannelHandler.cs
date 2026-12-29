// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>Accepts every open of its type, hands the channel to the test and serves it until it closes.</summary>
internal sealed class AcceptingChannelHandler(string channelType = SshChannelTypes.SESSION, SshChannelOptions? options = null) : ISshChannelHandler
{
	private readonly Channel<ISshChannel> _accepted = System.Threading.Channels.Channel.CreateUnbounded<ISshChannel>();

	public string ChannelType => channelType;

	public ValueTask<ISshChannel> NextAsync(CancellationToken cancellationToken) => _accepted.Reader.ReadAsync(cancellationToken);

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		ISshChannel channel = await request.AcceptAsync(options, cancellationToken);
		await _accepted.Writer.WriteAsync(channel, cancellationToken);
		await channel.Closed.WaitAsync(cancellationToken);
	}
}
