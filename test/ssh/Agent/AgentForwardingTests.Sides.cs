// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Agent.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent;

/// <summary>A client and a server of one name in one container, each with its own settings of agent forwarding.</summary>
public sealed partial class AgentForwardingTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AGENT-073")]
	public async Task SettingsOfTheServer_DoNotReachTheClientOfItsName(bool serverFirst)
	{
		static void Server(IServiceCollection services) => services.AddSshServer().ConfigureForwarding(static forwarding => forwarding.AddAgentForwarding(
			AgentHarness.OWNER,
			static options =>
			{
				options.PassAllRequests = true;
				options.MaximumChannels = 1;
			}));
		await using AgentHarness local = new();
		await using Forwarded forwarded = await ForwardAsync(
			local,
			before: serverFirst ? Server : null,
			configure: serverFirst ? null : static builder => Server(builder.Services));
		await using AgentWire first = await forwarded.OpenAsync(Token);
		await using AgentWire second = await forwarded.OpenAsync(Token);

		AgentMessage added = await second.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add("from afar"));

		Assert.Equal(AgentNumbers.FAILURE, added.Type);
		Assert.Equal(0U, await CountAsync(local));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AGENT-074")]
	public async Task SettingsOfTheClient_DoNotReachTheServerOfItsName(bool clientFirst)
	{
		static void Client(IServiceCollection services) => services.AddSshClient().ConfigureForwarding(static forwarding =>
			forwarding.AddAgentForwarding(AgentHarness.OWNER, static options => options.MaximumChannels = 1));
		await using AgentServerHost host = await AgentServerHost.StartAsync(
			Token,
			before: clientFirst ? Client : null,
			after: clientFirst ? null : Client);
		Channel<ISshChannel> opened = Channel.CreateUnbounded<ISshChannel>();
		await using AgentSshClient client = new(
			host.Connector,
			forwarding: false,
			configure: builder => builder.ConfigureChannels(channels =>
				channels.AddChannelHandler(AgentHarness.OWNER, new KeptChannels(AgentPeerHost.STANDARD_CHANNEL, opened.Writer))));
		ISshConnection connection = await client.ConnectAsync(Token);
		string address = await RunWithAgentAsync(host, connection, AgentPeerHost.STANDARD_REQUEST);
		ISshAgentConnector program = Connector(address);

		await using ISshDuplex first = await program.ConnectAsync(Token);
		await using ISshDuplex second = await program.ConnectAsync(Token);

		await opened.Reader.ReadAsync(Token);
		await opened.Reader.ReadAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-075")]
	public async Task SettingsOfBothSides_ReachTheClient()
	{
		await using AgentHarness local = new();
		await using Forwarded forwarded = await ForwardAsync(
			local,
			before: static services => services.AddSsh().ConfigureForwarding(static forwarding =>
				forwarding.AddAgentForwarding(AgentHarness.OWNER, static options => options.PassAllRequests = true)));
		await using AgentWire remote = await forwarded.OpenAsync(Token);

		AgentMessage added = await remote.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add("from afar"));

		Assert.Equal(AgentNumbers.SUCCESS, added.Type);
	}

	/// <summary>Accepts channels of one type and hands them on.</summary>
	private sealed class KeptChannels(string channelType, ChannelWriter<ISshChannel> opened) : ISshChannelHandler
	{
		public string ChannelType => channelType;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			opened.TryWrite(await request.AcceptAsync(cancellationToken: cancellationToken));
	}
}
