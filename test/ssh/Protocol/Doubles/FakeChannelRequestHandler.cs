// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A channel request handler as a consumer would supply one.</summary>
internal sealed class FakeChannelRequestHandler(string channelType, string requestName) : ISshChannelRequestHandler
{
	public string ChannelType => channelType;

	public string RequestName => requestName;

	public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}
