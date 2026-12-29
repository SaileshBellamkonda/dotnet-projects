// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A channel handler as a consumer would supply one.</summary>
internal sealed class FakeChannelHandler(string channelType) : ISshChannelHandler
{
	public string ChannelType => channelType;

	public ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
