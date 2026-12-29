// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>What forwarded connections may hold of one SSH connection, on either side of each forwarding.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingCapTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ForwardingCapTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task ServerAtItsLimit_RefusesAFurtherDirectChannel()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll(), configure: ServerLimit(1));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		SshForwardingEndpoint originator = new("127.0.0.1", 50000);
		await using ISshForwardedConnection first = await connection.OpenTcpConnectionAsync(target.Endpoint, originator, Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenTcpConnectionAsync(target.Endpoint, originator, Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
		await Sockets.AssertEchoAsync(first.Stream, Token);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CONN-019")]
	public async Task SideAtItsLimit_ClosesAFurtherConnectionToARemoteListener(bool serverHoldsTheLimit)
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.AllowAll(), configure: ServerLimit(serverHoldsTheLimit ? 1 : 8));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, configure: ClientLimit(serverHoldsTheLimit ? 8 : 1));
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0), target.Endpoint, Token);
		using TcpClient first = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);
		await Sockets.AssertEchoAsync(first.GetStream(), Token);

		using TcpClient second = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await AssertClosedAsync(second);
		await Sockets.AssertEchoAsync(first.GetStream(), Token);
	}

	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task ClientAtItsLimit_ClosesAFurtherConnectionToALocalListener()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, configure: ClientLimit(1));
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);
		using TcpClient first = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);
		await Sockets.AssertEchoAsync(first.GetStream(), Token);

		using TcpClient second = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await AssertClosedAsync(second);
		await Sockets.AssertEchoAsync(first.GetStream(), Token);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-026")]
	public async Task ForwardingIdleLimit_ClosesASilentCarriedConnection()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.AllowAll(), configure: ServerLimit(8, TimeSpan.FromMilliseconds(200)));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0), target.Endpoint, Token);
		using TcpClient silent = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await AssertClosedAsync(silent);
	}

	public void Dispose() => _timeout.Dispose();

	private static Action<ISshServerBuilder> ServerLimit(int channels, TimeSpan? idle = null) =>
		builder => builder.ConfigureTransport(transport => transport.UpdateLimits(ForwardingClient.OWNER, limits =>
		{
			limits.MaximumForwardingChannels = channels;
			limits.ForwardingIdleTimeout = idle;
		}));

	private static Action<ISshClientBuilder> ClientLimit(int channels) =>
		builder => builder.ConfigureTransport(transport => transport.UpdateLimits(
			ForwardingClient.OWNER, limits => limits.MaximumForwardingChannels = channels));

	private async Task AssertClosedAsync(TcpClient client)
	{
		try
		{
			Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1], Token));
		}
		catch (IOException)
		{
			// A reset is a close too.
		}
	}
}
