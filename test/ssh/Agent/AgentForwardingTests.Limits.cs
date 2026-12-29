// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>What a forwarding serves at most (RFC 9987 sections 7.3 and 10).</summary>
public sealed partial class AgentForwardingTests
{
	[Fact]
	[Trait("Case", "TC-AGENT-064")]
	public async Task AgentChannels_BeyondTheGreatestNumber_AreRefused()
	{
		await using AgentHarness local = new();
		await using Forwarded forwarded = await ForwardAsync(local, static options => options.MaximumChannels = 1);
		await using AgentWire first = await forwarded.OpenAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => forwarded.OpenAsync(Token));

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
		Assert.Equal(AgentNumbers.IDENTITIES_ANSWER, (await first.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-062")]
	public async Task SecondAgent_OnAConnectionThatForwardsOne_IsNotTakenOn()
	{
		await using AgentHarness first = new();
		await using AgentHarness second = new();
		await using AgentPeerHost host = new();
		await using AgentSshClient client = new(host.Connector);
		(ISshConnection connection, _) = await host.ConnectAsync(client, Token);
		await using ISshChannel one = await OpenSessionAsync(connection);
		await using ISshChannel two = await OpenSessionAsync(connection);
		Assert.True(await one.RequestAgentForwardingAsync(first, Token));

		await Assert.ThrowsAsync<InvalidOperationException>(async () => await two.RequestAgentForwardingAsync(second, Token));

		Assert.Single(host.Requests);
	}
}
