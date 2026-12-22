// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Forwarding types of a consumer's own, added with public types only, and the types the library does not have.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class PrivateProtocolTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PrivateProtocolTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-FWD-036")]
	public async Task RegisteredPrivateType_CarriesData()
	{
		TunnelProtocol protocol = new();
		RecordingConnector connector = new(protocolName: TunnelProtocol.PROTOCOL_NAME);
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			scope.AddForwardingProtocol(ForwardingClient.OWNER, protocol);
			scope.AddForwardingConnector(ForwardingClient.OWNER, connector);
			ForwardingServer.Allow(static context => context.ProtocolName == TunnelProtocol.PROTOCOL_NAME)(scope);
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		SshForwardingEndpoint target = new("lab", 0);
		SshChannelOptions options = new() { Data = protocol.EncodeChannelOpen(new SshForwardingOpen(target, new SshForwardingEndpoint(string.Empty, 0))) };

		ISshChannel channel = await connection.OpenChannelAsync(TunnelProtocol.PROTOCOL_NAME, options, Token);
		await Sockets.AssertEchoAsync(channel.Stream, Token);
		await channel.DisposeAsync();

		await channel.Closed.WaitAsync(Token);
		Assert.Equal(target, Assert.Single(connector.Targets));
	}

	[Fact]
	[Trait("Case", "TC-FWD-037")]
	public async Task UnknownPrivateNames_AreAnsweredWithFailures()
	{
		await using ForwardingServer server = ForwardingServer.Create();
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync(TunnelProtocol.PROTOCOL_NAME, cancellationToken: Token).AsTask());
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest(TunnelProtocol.PROTOCOL_NAME, default, WantReply: true), Token);

		Assert.Equal(SshChannelOpenFailureReason.UnknownChannelType, refused.FailureReason);
		Assert.False(reply.Succeeded);
	}

	[Fact]
	[Trait("Case", "TC-FWD-038")]
	public async Task PrivateTypeWithoutADomain_StopsTheStart()
	{
		await using ForwardingServer server = ForwardingServer.Create(
			configure: static builder => builder.ConfigureChannels(
				static channels => channels.AddChannelHandler(ForwardingClient.OWNER, new ChannelRecorder("tunnel"))));

		await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartAsync(Token));
	}

	// Unix domain sockets have no specification, so the library has no such channel type and answers as for any other.
	[Fact]
	[Trait("Case", "TC-FWD-039")]
	public async Task UnixSocketForwarding_IsNotOffered()
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync("direct-streamlocal@example.com", cancellationToken: Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.UnknownChannelType, refused.FailureReason);
	}

	public void Dispose() => _timeout.Dispose();
}
