// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Remote forwarding: <c>tcpip-forward</c>, its cancel and <c>forwarded-tcpip</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RemoteForwardingTests : IDisposable
{
	private const string DIRECT = "direct-tcpip";
	private const string FORWARDED = "forwarded-tcpip";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RemoteForwardingTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	// The attribute lists the ports a key may have the server listen on, and comes before the policies.
	[Theory]
	[InlineData("", false)]
	[InlineData("1", false)]
	[InlineData("1,{0}", true)]
	[Trait("Case", "TC-PKSUB-017")]
	public Task KeyWithReverseForward_ListensOnlyOnThePortsItLists(string ports, bool listens) =>
		AssertListensAsync("reverse-forward", ports, listens);

	[Theory]
	[InlineData("1", false)]
	[InlineData("localhost:{0}", false)]
	[InlineData("{0}", true)]
	[InlineData("127.0.0.1:{0}", true)]
	[Trait("Case", "TC-AUTHKEYS-007")]
	public Task KeyWithPermitListen_ListensOnlyWhereItLists(string places, bool listens) =>
		AssertListensAsync(SshAuthorizedKeyOption.PERMIT_LISTEN, places, listens);

	private async Task AssertListensAsync(string name, string value, bool listens)
	{
		using ECDsa algorithm = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(algorithm);
		int port = Sockets.FreePort();
		ConcurrentQueue<SshForwardingContext> judged = new();
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.Allow(context =>
			{
				judged.Enqueue(context);

				return true;
			}),
			configure: builder => builder.UsePublicKeyVerifier(
				ForwardingClient.OWNER,
				new OneRestriction(new(name, string.Format(CultureInfo.InvariantCulture, value, port), IsCritical: true))));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		SshConnectionIdentity identity = ForwardingClient.Identity() with
		{
			Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(key)] },
		};
		await using ISshConnection connection = await client.Client.ConnectAsync(identity, Token);

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", port), Token);

		Assert.Equal(listens, reply.Succeeded);
		Assert.Equal(listens, await Sockets.CanConnectAsync(IPAddress.Loopback, port, Token));
		Assert.Equal(listens ? 1 : 0, judged.Count);
	}

	[Fact]
	[Trait("Case", "TC-FWD-003")]
	public async Task ConnectionToTheServerListener_OpensAChannelWithItsAddresses()
	{
		ChannelRecorder opens = new(FORWARDED);
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(
			server.Connector,
			tcpForwarding: false,
			builder => builder.ConfigureChannels(channels => channels.AddChannelHandler(ForwardingClient.OWNER, opens)));
		await using ISshConnection connection = await client.ConnectAsync(Token);
		int port = Sockets.FreePort();

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", port), Token);
		using TcpClient remote = await Sockets.ConnectAsync(IPAddress.Loopback, port, Token);
		SshForwardingOpen open = Wire.ReadOpen(await opens.NextAsync(Token));

		IPEndPoint from = (IPEndPoint)remote.Client.LocalEndPoint!;
		Assert.True(reply.Succeeded);
		Assert.Equal(new SshForwardingEndpoint("127.0.0.1", port), open.Target);
		Assert.Equal(new SshForwardingEndpoint(from.Address.ToString(), from.Port), open.Originator);
		Assert.Equal(1, opens.Count);
	}

	[Fact]
	[Trait("Case", "TC-FWD-004")]
	public async Task EmptyAddress_ListensOnBothAddressFamilies()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint(string.Empty, 0), target.Endpoint, Token);

		Assert.SkipUnless(Socket.OSSupportsIPv6, "The machine has no IPv6.");
		foreach (IPAddress address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
		{
			using TcpClient remote = await Sockets.ConnectAsync(address, forwarding.Binding.Port, Token);
			await Sockets.AssertEchoAsync(remote.GetStream(), Token);
		}
	}

	[Theory]
	[InlineData("0.0.0.0", true, false)]
	[InlineData("::", false, true)]
	[Trait("Case", "TC-FWD-005")]
	public Task WildcardOfOneFamily_ListensOnThatFamily(string address, bool version4, bool version6) =>
		AssertFamiliesAsync(address, version4, version6);

	[Theory]
	[InlineData("localhost", true, true)]
	[InlineData("127.0.0.1", true, false)]
	[InlineData("::1", false, true)]
	[Trait("Case", "TC-FWD-006")]
	public Task LoopbackName_ListensOnThatLoopbackOnly(string address, bool version4, bool version6) =>
		AssertFamiliesAsync(address, version4, version6, loopbackOnly: true);

	[Fact]
	[Trait("Case", "TC-FWD-007")]
	public async Task Client_RefusesForwardingRequestsOfTheServer()
	{
		RecordingConnector connector = new();
		RecordingListenerFactory listener = new();
		await using PeerHost peer = new();
		await using ForwardingClient client = new(peer.Connector, configure: builder => builder.ConfigureForwarding(forwarding =>
		{
			ForwardingServer.With(connector)(forwarding);
			ForwardingServer.With(listener, allow: false)(forwarding);
		}));
		(_, SshConnection server) = await peer.ConnectAsync(client, Token);

		SshRequestReply reply = await server.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 8022), Token);
		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => server.OpenChannelAsync(DIRECT, Wire.Open("127.0.0.1", 22), Token).AsTask());

		Assert.False(reply.Succeeded);
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(listener.Bindings);
		Assert.Empty(connector.Targets);
	}

	[Fact]
	[Trait("Case", "TC-FWD-008")]
	public async Task PrivilegedPort_IsRefusedToAUserWithoutTheGrant()
	{
		RecordingListenerFactory listener = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(listener));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 80), Token);

		Assert.False(reply.Succeeded);
		Assert.Empty(listener.Bindings);
	}

	// The listener is a double, so the test needs no right to bind the port.
	[Fact]
	[Trait("Case", "TC-FWD-009")]
	public async Task PrivilegedPort_IsBoundForAUserWithTheGrant()
	{
		RecordingListenerFactory listener = new();
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.With(listener),
			static options => options.PrivilegedPortUsers.Add(ForwardingClient.USER));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 80), Token);

		Assert.True(reply.Succeeded);
		Assert.Equal(new SshForwardingEndpoint("127.0.0.1", 80), Assert.Single(listener.Bindings));
	}

	[Fact]
	[Trait("Case", "TC-FWD-010")]
	public async Task PortZero_ReplyNamesThePortOfTheListener()
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 0), Token);

		Assert.True(reply.Succeeded);
		int port = (int)new PeerDataReader(reply.Data).ReadUInt32();
		Assert.True(await Sockets.CanConnectAsync(IPAddress.Loopback, port, Token));
	}

	[Fact]
	[Trait("Case", "TC-FWD-011")]
	public async Task ForwardingOfPortZero_AlwaysAsksForAReply()
	{
		RequestRecorder listen = RequestRecorder.Listening(40000);
		await using PeerHost peer = new();
		peer.RequestHandlers.Add(listen);
		peer.RequestHandlers.Add(RequestRecorder.Cancelling());
		await using ForwardingClient client = new(peer.Connector);
		(ISshConnection connection, _) = await peer.ConnectAsync(client, Token);

		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("localhost", 0), new SshForwardingEndpoint("127.0.0.1", 80), Token);

		Assert.True((await listen.NextAsync(Token)).WantReply);
		Assert.Equal(40000, forwarding.Binding.Port);
	}

	[Fact]
	[Trait("Case", "TC-FWD-012")]
	public async Task OpenBeforeTheCancelReply_IsAccepted()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RequestRecorder cancel = RequestRecorder.Cancelling(release.Task);
		await using TcpTarget target = new();
		await using PeerHost peer = new();
		peer.RequestHandlers.Add(RequestRecorder.Listening());
		peer.RequestHandlers.Add(cancel);
		await using ForwardingClient client = new(peer.Connector);
		(ISshConnection connection, SshConnection server) = await peer.ConnectAsync(client, Token);
		SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint("localhost", 8022), target.Endpoint, Token);
		Task cancelled = forwarding.DisposeAsync().AsTask();
		await cancel.NextAsync(Token);

		await using ISshChannel channel = await server.OpenChannelAsync(FORWARDED, Wire.Open("localhost", 8022), Token);

		await Sockets.AssertEchoAsync(channel.Stream, Token);
		release.SetResult();
		await cancelled.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-FWD-013")]
	public async Task OpenAfterTheCancelReply_IsRefused()
	{
		await using PeerHost peer = new();
		peer.RequestHandlers.Add(RequestRecorder.Listening());
		peer.RequestHandlers.Add(RequestRecorder.Cancelling());
		await using ForwardingClient client = new(peer.Connector);
		(ISshConnection connection, SshConnection server) = await peer.ConnectAsync(client, Token);
		SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("localhost", 8022), new SshForwardingEndpoint("127.0.0.1", 80), Token);

		await forwarding.DisposeAsync();

		await AssertRefusedAsync(server, "localhost", 8022);
	}

	[Fact]
	[Trait("Case", "TC-FWD-014")]
	public async Task UnsolicitedForwardedChannel_IsRefused()
	{
		RecordingConnector connector = new();
		await using PeerHost peer = new();
		await using ForwardingClient client = new(
			peer.Connector,
			configure: builder => builder.ConfigureForwarding(ForwardingServer.With(connector)));
		(_, SshConnection server) = await peer.ConnectAsync(client, Token);

		await AssertRefusedAsync(server, "localhost", 8022);

		Assert.Empty(connector.Targets);
	}

	[Fact]
	[Trait("Case", "TC-FWD-015")]
	public async Task OpenForAnotherPortOrAddress_IsRefused()
	{
		await using PeerHost peer = new();
		peer.RequestHandlers.Add(RequestRecorder.Listening());
		peer.RequestHandlers.Add(RequestRecorder.Cancelling());
		await using ForwardingClient client = new(peer.Connector);
		(ISshConnection connection, SshConnection server) = await peer.ConnectAsync(client, Token);
		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("localhost", 8022), new SshForwardingEndpoint("127.0.0.1", 80), Token);

		await AssertRefusedAsync(server, "localhost", 8023);
		await AssertRefusedAsync(server, "127.0.0.1", 8022);
	}

	[Fact]
	[Trait("Case", "TC-FWD-016")]
	public async Task CancelOfPortZero_ClosesTheAllocatedPort()
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0), new SshForwardingEndpoint("127.0.0.1", 80), Token);
		int port = forwarding.Binding.Port;
		Assert.NotEqual(0, port);

		await forwarding.DisposeAsync();

		Assert.False(await Sockets.CanConnectAsync(IPAddress.Loopback, port, Token));
	}

	[Fact]
	[Trait("Case", "TC-FWD-017")]
	public async Task CancelByAnotherConnection_LeavesTheListener()
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection first = await client.ConnectAsync(Token);
		await using ISshConnection second = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await first.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0), new SshForwardingEndpoint("127.0.0.1", 80), Token);

		SshRequestReply reply = await second.SendGlobalRequestAsync(Wire.Cancel("127.0.0.1", forwarding.Binding.Port), Token);

		Assert.False(reply.Succeeded);
		Assert.True(await Sockets.CanConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token));
	}

	[Fact]
	[Trait("Case", "TC-FWD-018")]
	public async Task ForwardingWithoutASessionChannel_CarriesDataBothWays()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint("127.0.0.1", 0), target.Endpoint, Token);

		using TcpClient remote = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await Sockets.AssertEchoAsync(remote.GetStream(), Token);
	}

	[Fact]
	[Trait("Case", "TC-FWD-023")]
	public async Task ServerWithoutAPolicy_ListensForNobody()
	{
		RecordingListenerFactory listener = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(listener, allow: false));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 8022), Token);

		Assert.False(reply.Succeeded);
		Assert.Empty(listener.Bindings);
	}

	[Fact]
	[Trait("Case", "TC-FWD-032")]
	public async Task LostConnection_ClosesTheListenersOnBothSides()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding local = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);
		await using SshTcpForwarding remote = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint("127.0.0.1", 0), target.Endpoint, Token);
		int localPort = local.Binding.Port;
		int remotePort = remote.Binding.Port;
		using TcpClient toLocal = await Sockets.ConnectAsync(IPAddress.Loopback, localPort, Token);
		await Sockets.AssertEchoAsync(toLocal.GetStream(), Token);
		using TcpClient toRemote = await Sockets.ConnectAsync(IPAddress.Loopback, remotePort, Token);
		await Sockets.AssertEchoAsync(toRemote.GetStream(), Token);

		server.Drop();
		await local.Closed.WaitAsync(Token);
		await remote.Closed.WaitAsync(Token);

		// The server end closes its listener on its own time, so the bind is tried until the test times out.
		while (await Sockets.CanConnectAsync(IPAddress.Loopback, remotePort, Token))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}

		Sockets.AssertCanListen(localPort);
		Sockets.AssertCanListen(remotePort);
	}

	[Fact]
	[Trait("Case", "TC-FWD-033")]
	public async Task SeventeenthListener_IsRefusedAndTheOthersStay()
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		List<int> ports = [];

		for (int index = 0; index < 16; index++)
		{
			SshRequestReply held = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 0), Token);
			Assert.True(held.Succeeded);
			ports.Add((int)new PeerDataReader(held.Data).ReadUInt32());
		}

		SshRequestReply extra = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 0), Token);

		Assert.False(extra.Succeeded);
		foreach (int port in ports)
		{
			Assert.True(await Sockets.CanConnectAsync(IPAddress.Loopback, port, Token));
		}
	}

	public void Dispose() => _timeout.Dispose();

	private async Task AssertFamiliesAsync(string address, bool version4, bool version6, bool loopbackOnly = false)
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint(address, 0), new SshForwardingEndpoint("127.0.0.1", 80), Token);

		Assert.SkipUnless(Socket.OSSupportsIPv6, "The machine has no IPv6.");
		Assert.Equal(version4, await Sockets.CanConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token));
		Assert.Equal(version6, await Sockets.CanConnectAsync(IPAddress.IPv6Loopback, forwarding.Binding.Port, Token));

		if (loopbackOnly && Sockets.ExternalAddress() is { } external)
		{
			Assert.False(await Sockets.CanConnectAsync(external, forwarding.Binding.Port, Token));
		}
	}

	private async Task AssertRefusedAsync(SshConnection server, string address, int port)
	{
		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => server.OpenChannelAsync(FORWARDED, Wire.Open(address, port), Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
	}
}
