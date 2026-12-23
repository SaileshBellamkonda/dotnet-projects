// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Tunnels.X11.Doubles;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// X11 forwarding: the request, the <c>x11</c> channels and what is refused.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class X11Tests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public X11Tests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-X11-001")]
	public async Task Request_CarriesTheProtocolAHexadecimalCookieAndTheScreen()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(ISshConnection connection, _) = await host.ConnectAsync(client, Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		Assert.True(await session.RequestX11ForwardingAsync(display, cancellationToken: Token));

		PeerDataReader reader = new(Assert.Single(host.Requests));
		Assert.False(reader.ReadBoolean());
		Assert.Equal("MIT-MAGIC-COOKIE-1", reader.ReadText());
		Assert.Matches("^[0-9a-f]{32}$", reader.ReadText());
		Assert.Equal(3u, reader.ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-X11-002")]
	public async Task ChannelFromTheServer_ReachesTheDisplay()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);

		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		Assert.Equal(0, display.Connections);
		await WriteAsync(channel.Stream, Setup(bigEndian: false, FakeCookie(host)));

		await using InMemoryCarrier program = await display.AcceptAsync(Token);
		Assert.Equal(1, display.Connections);
	}

	[Fact]
	[Trait("Case", "TC-X11-002")]
	public async Task ProgramOnTheServer_OpensAChannelThatNamesIt()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		OpenRecorder opens = new();
		await using X11Client client = new(
			server.Connector,
			x11Forwarding: false,
			builder => builder.ConfigureChannels(channels => channels.AddChannelHandler(X11Client.OWNER, opens)));
		ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel session = await OpenSessionAsync(connection);
		Assert.True(await SendRequestAsync(session, new string('a', 32)));

		server.Listeners.Connect(new SshForwardingEndpoint("127.0.0.1", 40000));

		PeerDataReader reader = new(await opens.Data.Task.WaitAsync(Token));
		Assert.Equal("127.0.0.1", reader.ReadText());
		Assert.Equal(40000u, reader.ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-X11-004")]
	public async Task EachSession_GetsAnotherRandomCookie()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(ISshConnection connection, _) = await host.ConnectAsync(client, Token);
		await using ISshChannel first = await OpenSessionAsync(connection);
		await using ISshChannel second = await OpenSessionAsync(connection);

		Assert.True(await first.RequestX11ForwardingAsync(display, cancellationToken: Token));
		Assert.True(await second.RequestX11ForwardingAsync(display, cancellationToken: Token));

		string[] cookies = [.. host.Requests.Select(CookieOf)];
		Assert.Equal(2, cookies.Length);
		Assert.NotEqual(cookies[0], cookies[1]);
		Assert.All(cookies, cookie => Assert.Equal(16, Convert.FromHexString(cookie).Length));
		Assert.DoesNotContain(Convert.ToHexStringLower(DisplayDouble.RealCookie), cookies);
	}

	[Fact]
	[Trait("Case", "TC-X11-011")]
	public async Task ChannelNobodyAskedFor_IsRefused()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		(_, ISshConnection server) = await host.ConnectAsync(client, Token);

		await AssertRefusedAsync(server, SshChannelOpenFailureReason.AdministrativelyProhibited);
	}

	[Fact]
	[Trait("Case", "TC-X11-012")]
	public async Task RequestOfOneConnection_DoesNotOpenAnother()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		await ForwardAsync(host, client, display);
		(_, ISshConnection other) = await host.ConnectAsync(client, Token);

		await AssertRefusedAsync(other, SshChannelOpenFailureReason.AdministrativelyProhibited);

		Assert.Equal(0, display.Connections);
	}

	[Fact]
	[Trait("Case", "TC-X11-013")]
	public async Task ChannelFromAClient_IsRefusedByAServer()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		await using X11Client client = new(server.Connector, x11Forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);

		await AssertRefusedAsync(connection, SshChannelOpenFailureReason.AdministrativelyProhibited);
	}

	[Fact]
	[Trait("Case", "TC-X11-014")]
	public async Task SingleConnection_ServesTheFirstOnly()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display, singleConnection: true);
		Assert.True(new PeerDataReader(Assert.Single(host.Requests)).ReadBoolean());

		await using ISshChannel first = await X11PeerHost.OpenX11Async(server, Token);
		await AssertRefusedAsync(server, SshChannelOpenFailureReason.AdministrativelyProhibited);
		await WriteAsync(first.Stream, Setup(bigEndian: false, FakeCookie(host)));

		await using InMemoryCarrier program = await display.AcceptAsync(Token);
		Assert.Equal(1, display.Connections);
	}

	[Fact]
	[Trait("Case", "TC-X11-014")]
	public async Task SingleConnectionOfAnotherSession_IsServedWhileTheFirstIsCarried()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(ISshConnection connection, ISshConnection server, _) = await ForwardAsync(host, client, display, singleConnection: true);
		await using ISshChannel second = await OpenSessionAsync(connection);
		Assert.True(await second.RequestX11ForwardingAsync(display, singleConnection: true, Token));
		string[] cookies = [.. host.Requests.Select(static request => CookieOf(request))];

		await using ISshChannel first = await X11PeerHost.OpenX11Async(server, Token);
		byte[] setup = Setup(bigEndian: false, Convert.FromHexString(cookies[0]));
		await WriteAsync(first.Stream, setup);
		await using InMemoryCarrier firstFar = await display.AcceptAsync(Token);
		await ReadAsync(firstFar.Stream, setup.Length);
		await using ISshChannel other = await X11PeerHost.OpenX11Async(server, Token);
		await WriteAsync(other.Stream, Setup(bigEndian: false, Convert.FromHexString(cookies[1])));
		await using InMemoryCarrier otherFar = await display.AcceptAsync(Token);

		Assert.Equal(Setup(bigEndian: false, DisplayDouble.RealCookie), await ReadAsync(otherFar.Stream, setup.Length));
	}

	[Fact]
	[Trait("Case", "TC-X11-016")]
	public async Task ServerWithoutAPolicy_RefusesAndListensNowhere()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: false, Token);
		await using X11Client client = new(server.Connector);
		ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		Assert.False(await session.RequestX11ForwardingAsync(new DisplayDouble(), cancellationToken: Token));

		Assert.Empty(server.Listeners.Bindings);
	}

	// Requests of one channel are handled in order, so the shell reply shows that nothing was sent before it.
	[Fact]
	[Trait("Case", "TC-X11-017")]
	public async Task ShellWithoutForwarding_SendsNoRequest()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		(ISshConnection connection, _) = await host.ConnectAsync(client, Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		await using ISshRemoteProgram shell = await client.Sessions.StartShellAsync(session, cancellationToken: Token);

		Assert.Empty(host.Requests);
	}

	[Fact]
	[Trait("Case", "TC-X11-018")]
	public async Task RefusedRequest_IsReportedAndLeavesNothingOpen()
	{
		await using X11PeerHost host = new() { Accepts = false };
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(ISshConnection connection, ISshConnection server) = await host.ConnectAsync(client, Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		Assert.False(await session.RequestX11ForwardingAsync(display, cancellationToken: Token));

		await AssertRefusedAsync(server, SshChannelOpenFailureReason.AdministrativelyProhibited);
		Assert.Equal(0, display.Connections);
	}

	[Fact]
	[Trait("Case", "TC-X11-019")]
	public async Task CookieThatIsNotHexadecimal_IsRefused()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		await using X11Client client = new(server.Connector, x11Forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		Assert.False(await SendRequestAsync(session, "not-hex!"));

		Assert.Empty(server.Listeners.Bindings);
	}

	[Fact]
	[Trait("Case", "TC-X11-020")]
	public async Task DisplayThatDoesNotAnswer_ClosesTheChannel()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new() { Down = true };
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);

		await WriteAsync(channel.Stream, Setup(bigEndian: false, FakeCookie(host)));

		await channel.Closed.WaitAsync(Token);
	}

	// The channels of programs are forwarded connections, which share a limit of their own below that of all channels,
	// so that whoever can reach the server's display cannot take the channels of the application.
	[Fact]
	[Trait("Case", "TC-X11-021")]
	public async Task FloodOfPrograms_IsStoppedAtTheChannelLimit()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		List<ISshChannel> open = [];
		SshChannelOpenException? refused = null;

		while (refused is null && open.Count <= 101)
		{
			try
			{
				open.Add(await X11PeerHost.OpenX11Async(server, Token));
			}
			catch (SshChannelOpenException exception)
			{
				refused = exception;
			}
		}

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused?.FailureReason);
		Assert.Equal(new SshLimits().MaximumForwardingChannels, open.Count);
		Assert.Equal(0, display.Connections);
	}

	[Fact]
	[Trait("Case", "TC-X11-022")]
	public async Task LostConnection_ClosesTheDisplayListener()
	{
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token);
		await using X11Client client = new(server.Connector);
		ISshConnection connection = await client.ConnectAsync(Token);
		ISshChannel session = await OpenSessionAsync(connection);
		Assert.True(await session.RequestX11ForwardingAsync(new DisplayDouble(), cancellationToken: Token));
		Assert.Single(server.Listeners.Bindings);

		server.Drop();

		await server.Listeners.Disposed.WaitAsync(Token);
	}

	public void Dispose() => _timeout.Dispose();

	private static string CookieOf(ReadOnlyMemory<byte> request)
	{
		PeerDataReader reader = new(request);
		reader.ReadBoolean();
		reader.ReadText();

		return reader.ReadText();
	}

	private Task<ISshChannel> OpenSessionAsync(ISshConnection connection) => connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();

	private Task<bool> SendRequestAsync(ISshChannel session, string cookie)
	{
		byte[] data = new PeerDataWriter().WriteBoolean(false).WriteString("MIT-MAGIC-COOKIE-1").WriteString(cookie).WriteUInt32(0).ToArray();

		return session.SendRequestAsync(new SshRequest("x11-req", data, WantReply: true), Token).AsTask();
	}

	private async Task<(ISshConnection Client, ISshConnection Server, ISshChannel Session)> ForwardAsync(
		X11PeerHost host,
		X11Client client,
		DisplayDouble display,
		bool singleConnection = false)
	{
		(ISshConnection connection, ISshConnection server) = await host.ConnectAsync(client, Token);
		ISshChannel session = await OpenSessionAsync(connection);
		Assert.True(await session.RequestX11ForwardingAsync(display, singleConnection, Token));

		return (connection, server, session);
	}

	private async Task AssertRefusedAsync(ISshConnection opener, SshChannelOpenFailureReason reason)
	{
		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => X11PeerHost.OpenX11Async(opener, Token));

		Assert.Equal(reason, refused.FailureReason);
	}

	/// <summary>Keeps the data of the first <c>x11</c> open and accepts it.</summary>
	private sealed class OpenRecorder : ISshChannelHandler
	{
		public string ChannelType => "x11";

		public TaskCompletionSource<ReadOnlyMemory<byte>> Data { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			Data.TrySetResult(request.Data.ToArray());
			await request.AcceptAsync(cancellationToken: cancellationToken);
		}
	}
}
