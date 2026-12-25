// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.ThirdPartyExtension;
using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

// Specification: RFC 4254 sections 4, 5.1 and 7; RFC 4251 section 6. The protocol of the third-party sample, which is
// compiled without a view of any internal type.
public sealed partial class PrivateProtocolTests
{
	private static SshForwardingEndpoint Originator { get; } = new("127.0.0.1", 4000);

	private static Action<ISshForwardingBuilder> Sample { get; } = static scope =>
	{
		scope.AddSampleForwarding();
		ForwardingServer.Allow(static context => context.ProtocolName == SampleNames.FORWARDING_PROTOCOL)(scope);
	};

	private static ForwardingClient SampleClient(ForwardingServer server) => new(
		server.Connector,
		tcpForwarding: false,
		configure: static builder => builder.ConfigureForwarding(static scope => scope.AddSampleForwarding()));

	[Fact]
	[Trait("Case", "TC-FWD-036")]
	public async Task SampleProtocol_CarriesDataThroughAChannelTheClientOpens()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(Sample);
		await server.StartAsync(Token);
		await using ForwardingClient client = SampleClient(server);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await using (ISshChannel channel = await connection.OpenSampleForwardingAsync(target.Endpoint, Originator, Token))
		{
			await Sockets.AssertEchoAsync(channel.Stream, Token);
		}

		Assert.Equal(1, target.Accepted);
	}

	[Fact]
	[Trait("Case", "TC-FWD-036")]
	public async Task SampleProtocol_CarriesDataThroughAPortTheServerListensOn()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(Sample);
		await server.StartAsync(Token);
		await using ForwardingClient client = SampleClient(server);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		ISshRemoteForwardingConnection remote = Assert.IsAssignableFrom<ISshRemoteForwardingConnection>(connection);

		await using ISshRemoteForwarding forwarding = await remote.ForwardRemoteAsync(
			SampleNames.FORWARDING_PROTOCOL,
			new SshForwardingEndpoint("127.0.0.1", 0),
			target.Endpoint,
			Token);
		using TcpClient caller = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await Sockets.AssertEchoAsync(caller.GetStream(), Token);
		Assert.Equal(1, target.Accepted);
	}

	[Fact]
	[Trait("Case", "TC-FWD-036")]
	public async Task SampleProtocolWithoutAPolicy_IsRefused()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(static scope => scope.AddSampleForwarding());
		await server.StartAsync(Token);
		await using ForwardingClient client = SampleClient(server);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenSampleForwardingAsync(target.Endpoint, Originator, Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Equal(0, target.Accepted);
	}

	// The sample is registered on this client only; the server of the test has TCP forwarding and allows everything.
	[Fact]
	[Trait("Case", "TC-FWD-037")]
	public async Task PeerWithoutTheSample_RefusesBothWaysAndKeepsTheConnection()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = SampleClient(server);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		ISshRemoteForwardingConnection remote = Assert.IsAssignableFrom<ISshRemoteForwardingConnection>(connection);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenSampleForwardingAsync(target.Endpoint, Originator, Token).AsTask());
		await Assert.ThrowsAsync<SshException>(() => remote.ForwardRemoteAsync(
			SampleNames.FORWARDING_PROTOCOL,
			new SshForwardingEndpoint("127.0.0.1", 0),
			target.Endpoint,
			Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.UnknownChannelType, refused.FailureReason);
		Assert.Equal(0, target.Accepted);
		Assert.False(connection.Closed.IsCompleted);
	}
}
