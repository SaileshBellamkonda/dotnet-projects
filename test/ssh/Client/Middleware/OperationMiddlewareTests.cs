// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.HostKeys.Rotation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.PublicKeys;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Tunnels.Tcp;

using Microsoft.Extensions.DependencyInjection;

// The SFTP client and the hook of a connection are experimental.
#pragma warning disable GBSSH001, GBSSH007

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// What a client starts is asked of its operation middleware before it is recorded or sent, and what it sends on its own
/// is not.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationMiddlewareTests : IDisposable
{
	private const string CUSTOM = "custom@tests.invalid";
	private const string KEEPALIVE = "keepalive@gold-bull.in";
	private const string PROOF = "hostkeys-prove-00@openssh.com";
	private const string HOOKED = "hooked@tests.invalid";
	private const string ADDRESS = "192.0.2.80";
	private const int PORT = 8022;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshOperationMiddlewareContext> _probe = new();
	private readonly AuditLog _audit = new();
	private readonly Served _served = new();

	public OperationMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCLI-013")]
	public async Task EachOperation_IsAskedOnceBeforeItIsRecorded()
	{
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, Operations);
		List<(int Before, int After)> recorded = [];
		_probe.Behaviour = async (context, next, cancellationToken) =>
		{
			int before = Allowed();
			await next(context, cancellationToken);
			recorded.Add((before, Allowed()));
		};
		await using ISshConnection connection = await ConnectAsync(client, Token);

		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		await using ISshChannel custom = await connection.OpenChannelAsync(CUSTOM, cancellationToken: Token);
		await session.SendRequestAsync(SshSessionRequests.Command("uptime"), Token);
		await session.SendRequestAsync(SshSessionRequests.Shell(), Token);
		await session.SendRequestAsync(SshSessionRequests.Subsystem("echo"), Token);
		await using ISshRemoteForwarding forwarding = await ForwardAsync(connection, Token);

		Assert.Equal(
			[
				SshClientOperationKind.ChannelOpen,
				SshClientOperationKind.ChannelOpen,
				SshClientOperationKind.Command,
				SshClientOperationKind.Shell,
				SshClientOperationKind.Subsystem,
				SshClientOperationKind.Forwarding,
			],
			_probe.Calls.Select(static context => context.Kind));
		Assert.All(recorded, static counts => Assert.Equal(counts.Before + 1, counts.After));
	}

	[Theory]
	[Trait("Case", "TC-MWCLI-014")]
	[InlineData(SshChannelTypes.SESSION)]
	[InlineData(CUSTOM)]
	public async Task RefusedChannelOpen_SendsNothingAndRecordsADenial(string channelType)
	{
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, Operations);
		_probe.Refuse();
		await using ISshConnection connection = await ConnectAsync(client, Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await connection.OpenChannelAsync(channelType, cancellationToken: Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		await FlushAsync(connection, Token);
		Assert.Empty(_served.Channels);
		SshAuditEvent denied = Assert.Single(_audit.Of(SshAuditEventTypes.CHANNEL));
		Assert.Equal((SshAuditOutcome.Denied, channelType), (denied.Outcome, denied.Target));
		Assert.EndsWith("operations", denied.Properties["middleware"], StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-015")]
	public async Task RefusedProgramStart_SendsNoRequestAndRecordsADenial()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = Client(server, Operations);
		_probe.Behaviour = static (context, next, cancellationToken) =>
			context.Kind == SshClientOperationKind.ChannelOpen ? next(context, cancellationToken) : ValueTask.CompletedTask;
		await using ISshConnection connection = await ConnectAsync(client, Token);
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		foreach (SshRequest start in new[] { SshSessionRequests.Command("uptime"), SshSessionRequests.Shell(), SshSessionRequests.Subsystem("echo") })
		{
			SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
				async () => await session.SendRequestAsync(start, Token));
			Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		}

		// Requests arrive in order, so what comes after proves that nothing came before.
		await session.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token);
		Assert.Equal([SshSessionRequestNames.ENVIRONMENT], program.TakeRequests().Select(static request => request.Name));
		Assert.Equal(
			[
				(SshAuditEventTypes.COMMAND, SshAuditOutcome.Denied, null, "uptime"),
				(SshAuditEventTypes.COMMAND, SshAuditOutcome.Denied, "shell", null),
				(SshAuditEventTypes.SUBSYSTEM, SshAuditOutcome.Denied, null, "echo"),
			],
			_audit.Events
				.Where(static item => item.Type is SshAuditEventTypes.COMMAND or SshAuditEventTypes.SUBSYSTEM)
				.Select(static item => (item.Type, item.Outcome, (string?)item.Action, (string?)item.Target)));
		Assert.All(
			_audit.Events.Where(static item => item.Outcome == SshAuditOutcome.Denied),
			static item => Assert.EndsWith("operations", item.Properties["middleware"], StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-016")]
	public async Task FeatureMiddleware_IsAskedAboutItsOwnKindOnly()
	{
		Probe<SshClientCommandMiddlewareContext> commands = new();
		Probe<SshClientShellMiddlewareContext> shells = new();
		Probe<SshClientSubsystemMiddlewareContext> subsystems = new();
		Probe<SshClientForwardingMiddlewareContext> forwardings = new();
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, builder =>
		{
			Operations(builder);
			builder.AddMiddleware(TestClient.OWNER, "commands", commands);
			builder.AddMiddleware(TestClient.OWNER, "shells", shells);
			builder.AddMiddleware(TestClient.OWNER, "subsystems", subsystems);
			builder.AddMiddleware(TestClient.OWNER, "forwardings", forwardings);
		});
		await using ISshConnection connection = await ConnectAsync(client, Token);
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		await session.SendRequestAsync(
			SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100", Size = new SshTerminalSize(80, 24, 0, 0) }),
			Token);
		await session.SendRequestAsync(SshSessionRequests.Command("uptime"), Token);
		await session.SendRequestAsync(SshSessionRequests.Shell(), Token);
		await session.SendRequestAsync(SshSessionRequests.Subsystem("echo"), Token);
		await using ISshRemoteForwarding forwarding = await ForwardAsync(connection, Token);

		Assert.Equal("uptime", Assert.Single(commands.Calls).Command);
		Assert.Equal("vt100", Assert.Single(shells.Calls).Terminal?.Type);
		Assert.Equal("echo", Assert.Single(subsystems.Calls).SubsystemName);
		SshClientForwardingMiddlewareContext listen = Assert.Single(forwardings.Calls);
		Assert.Equal(
			(SshForwardingKind.Tcp, SshForwardingOperation.Listen, (SshForwardingEndpoint?)new SshForwardingEndpoint(ADDRESS, PORT)),
			(listen.ForwardingKind, listen.Direction, listen.Target));
		Assert.Equal(5, _probe.Calls.Count);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-017")]
	public async Task BaseContext_SeesTheConnectAndTheOperations()
	{
		Probe<SshClientContext> all = new();
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, builder => builder.AddMiddleware(TestClient.OWNER, "all", all));
		await using ISshConnection connection = await ConnectAsync(client, Token);
		await using ISshChannel session = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		await session.SendRequestAsync(SshSessionRequests.Command("uptime"), Token);

		Assert.Equal(
			[typeof(SshConnectMiddlewareContext), typeof(SshOperationMiddlewareContext), typeof(SshClientCommandMiddlewareContext)],
			all.Calls.Select(static context => context.GetType()));
		Assert.Single(all.Calls.Select(static context => context.Items).Distinct());
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-018")]
	public async Task RefusedRemoteForwarding_IsNotAsked()
	{
		Probe<SshClientForwardingMiddlewareContext> forwardings = new();
		forwardings.Refuse();
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, builder =>
		{
			AddTcp(builder);
			builder.AddMiddleware(TestClient.OWNER, "forwardings", forwardings);
		});
		await using ISshConnection connection = await ConnectAsync(client, Token);
		ArrayBufferWriter<byte> binding = new();
		SshDataWriter writer = new(binding);
		writer.WriteString(Encoding.UTF8.GetBytes(ADDRESS));
		writer.WriteUInt32(PORT);

		SshChannelOpenException forwarded = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await ForwardAsync(connection, Token));
		SshChannelOpenException sent = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await connection.SendGlobalRequestAsync(new SshRequest("tcpip-forward", binding.WrittenMemory, WantReply: true), Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, forwarded.FailureReason);
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, sent.FailureReason);
		await FlushAsync(connection, Token);
		Assert.Equal([CUSTOM], _served.Requests);
		Assert.Equal(
			[(SshAuditOutcome.Denied, ADDRESS + ":" + PORT), (SshAuditOutcome.Denied, ADDRESS + ":" + PORT)],
			_audit.Of(SshAuditEventTypes.FORWARDING).Select(static item => (item.Outcome, item.Target!)));
	}

	[Theory]
	[Trait("Case", "TC-MWCLI-019")]
	[InlineData("direct-tcpip", "forwarding", true)]
	[InlineData("direct-tcpip", "attach", true)]
	[InlineData("resume@gold-bull.in", "new", true)]
	[InlineData("resume@gold-bull.in", "forwarding", true)]
	[InlineData("resume@gold-bull.in", "trailing", true)]
	[InlineData("resume@gold-bull.in", "attach", false)]
	[InlineData("other@gold-bull.in", "attach", true)]
	[InlineData(SshChannelTypes.SESSION, "attach", true)]
	public async Task AnythingButAReattach_IsNotTakenPastTheMiddleware(string channelType, string data, bool session)
	{
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, Operations);
		await using ISshConnection connection = await ConnectAsync(client, Token);
		SshChannelOptions options = new() { Data = OpenData(data), IsSession = session };

		await Assert.ThrowsAsync<ArgumentException>(
			async () => await ((ISshReattachingConnection)connection).ReattachSessionAsync(channelType, options, Token));

		await FlushAsync(connection, Token);
		Assert.Empty(_served.Channels);
		Assert.Empty(_audit.Of(SshAuditEventTypes.CHANNEL));
	}

	// The data of a channel open: of a forwarding, of a new resumable session, or of an attach to a held one.
	private static byte[] OpenData(string kind)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);

		switch (kind)
		{
			case "forwarding":
				writer.WriteString(Encoding.UTF8.GetBytes(ADDRESS));
				writer.WriteUInt32(PORT);
				writer.WriteString("127.0.0.1"u8);
				writer.WriteUInt32(0);
				break;
			case "new":
				writer.WriteByte(0);
				writer.WriteUInt32(1024);
				break;
			default:
				writer.WriteByte(1);
				writer.WriteUInt32(1);
				writer.WriteString(new byte[32]);
				writer.WriteString(new byte[32]);
				writer.WriteUInt64(0);

				if (kind == "trailing")
				{
					writer.WriteByte(0);
				}

				break;
		}

		return data.WrittenSpan.ToArray();
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-020")]
	public async Task RefusedSubsystem_LeavesNoSftpOrPublicKeyClient()
	{
		Probe<SshClientSubsystemMiddlewareContext> subsystems = new();
		subsystems.Refuse();
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = Client(server, builder =>
		{
			builder.AddMiddleware(TestClient.OWNER, "subsystems", subsystems);
			builder.ConfigureChannels(channels => channels.AddSftpClient(TestClient.OWNER, static options => options.Enabled = true));
		});
		await using ISshConnection connection = await ConnectAsync(client, Token);

		await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Resolve<ISshSftpClientFactory>().OpenAsync(connection, Token));
		await (await program.NextChannelAsync(Token)).Closed.WaitAsync(Token);
		await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await SshPublicKeyClient.OpenAsync(connection, cancellationToken: Token));
		await (await program.NextChannelAsync(Token)).Closed.WaitAsync(Token);

		Assert.Equal(2, subsystems.Calls.Count);
		Assert.Empty(program.TakeRequests());
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-021")]
	public async Task TrafficTheClientMakesItself_IsNotAsked()
	{
		Probe<SshClientContext> all = new();
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, builder =>
		{
			builder.AddMiddleware(TestClient.OWNER, "all", all);
			builder.AddHostKeyRotation(TestClient.OWNER);
			builder.UpdateKeepaliveOptions(TestClient.OWNER, static options => options.Interval = TimeSpan.FromMilliseconds(20));
			builder.Services.AddSingleton<ISshClientConnectionHook>(new Hook());
		});
		await using ISshConnection connection = await ConnectAsync(client, Token);
		SshConnection served = await server.ConnectionAsync(0, Token);
		ArrayBufferWriter<byte> keys = new();
		SshDataWriter writer = new(keys);
		writer.WriteString(server.Server.OtherKey().Blob.Span);

		// A key the client does not know yet makes it ask for a proof.
		_ = await served.SendGlobalRequestAsync(new SshRequest("hostkeys-00@openssh.com", keys.WrittenMemory, WantReply: false), Token);
		await _served.WaitForAsync(PROOF, Token);
		await _served.WaitForAsync(KEEPALIVE, Token);
		await _served.WaitForAsync(HOOKED, Token);

		Assert.IsType<SshConnectMiddlewareContext>(Assert.Single(all.Calls));
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-022")]
	public async Task LocalForwarding_IsAskedForEachLocalConnection()
	{
		Probe<SshClientForwardingMiddlewareContext> forwardings = new();
		int asked = 0;
		forwardings.Behaviour = (context, next, cancellationToken) =>
			Interlocked.Increment(ref asked) == 1 ? next(context, cancellationToken) : ValueTask.CompletedTask;
		await using ServingServer server = new(_served.Configure);
		await using TestClient client = Client(server, builder =>
		{
			AddTcp(builder);
			builder.AddMiddleware(TestClient.OWNER, "forwardings", forwardings);
		});
		await using ISshConnection connection = await ConnectAsync(client, Token);
		await using SshTcpForwarding forwarding =
			await connection.ForwardLocalTcpAsync(new SshForwardingEndpoint(ADDRESS, PORT), cancellationToken: Token);

		using TcpClient first = new();
		await first.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);
		await _served.WaitForChannelsAsync(1, Token);
		using TcpClient second = new();
		await second.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		Assert.Equal(0, await ReadToCloseAsync(second, Token));
		await FlushAsync(connection, Token);
		Assert.Equal(["direct-tcpip"], _served.Channels);
		Assert.All(forwardings.Calls, static context => Assert.Equal(SshForwardingOperation.Connect, context.Direction));
		Assert.Equal(2, forwardings.Calls.Count);
	}

	private static void AddTcp(ISshClientBuilder builder) =>
		builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(TestClient.OWNER));

	private void Operations(ISshClientBuilder builder)
	{
		AddTcp(builder);
		builder.AddMiddleware(TestClient.OWNER, "operations", _probe);
	}

	private TestClient Client(ServingServer server, Action<ISshClientBuilder> configure) => new(
		server.Connector,
		builder =>
		{
			builder.ConfigureAuthentication(authentication =>
				authentication.UseKnownHostStore(TestClient.OWNER, new MemoryKnownHostStore(server.Server.Entry())));
			builder.ConfigureGovernance(governance => governance.AddAuditSink(TestClient.OWNER, "test", _audit));
			configure(builder);
		});

	private static async Task<ISshConnection> ConnectAsync(TestClient client, CancellationToken cancellationToken = default) => await client.ConnectAsync(TestClient.Identity(), cancellationToken);

	private static async Task<ISshRemoteForwarding> ForwardAsync(ISshConnection connection, CancellationToken cancellationToken = default) =>
		await ((ISshRemoteForwardingConnection)connection).ForwardRemoteAsync(
			"tcpip",
			new SshForwardingEndpoint(ADDRESS, PORT),
			new SshForwardingEndpoint("127.0.0.1", 80),
			cancellationToken);

	// What the server has taken by the time it answers this has arrived before.
	private static async Task FlushAsync(ISshConnection connection, CancellationToken cancellationToken = default) =>
		_ = await connection.SendGlobalRequestAsync(new SshRequest(CUSTOM, default, WantReply: true), cancellationToken);

	private int Allowed() => _audit.Events.Count(static item =>
		item.Outcome == SshAuditOutcome.Success
		&& item.Type is SshAuditEventTypes.CHANNEL or SshAuditEventTypes.COMMAND or SshAuditEventTypes.SUBSYSTEM or SshAuditEventTypes.FORWARDING);

	private static async Task<int> ReadToCloseAsync(TcpClient client, CancellationToken cancellationToken = default)
	{
		try
		{
			return await client.GetStream().ReadAsync(new byte[1], cancellationToken);
		}
		catch (IOException)
		{
			// A reset closes it too.
			return 0;
		}
	}

	private sealed class Hook : ISshClientConnectionHook, ISshConnectionHookSession
	{
		public IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers => [];

		public ISshConnectionHookSession Attach(SshClientConnectionSetup setup) => this;

		public async ValueTask StartedAsync(ISshConnection connection, CancellationToken cancellationToken) =>
			await connection.SendGlobalRequestAsync(new SshRequest(HOOKED, default, WantReply: false), cancellationToken);
	}

	// What a server takes: the channels that are opened and the global requests.
	private sealed class Served
	{
		private readonly ConcurrentQueue<string> _channels = new();
		private readonly ConcurrentQueue<string> _requests = new();

		public IReadOnlyList<string> Channels => [.. _channels];

		public IReadOnlyList<string> Requests => [.. _requests];

		public void Configure(SshConnectionOptions options)
		{
			new ProgramDouble().Configure(options);
			options.ChannelHandlers = [.. new[] { SshChannelTypes.SESSION, CUSTOM, "direct-tcpip" }.Select(type => new ChannelTaker(this, type))];
			options.GlobalRequestHandlers =
				[.. new[] { "tcpip-forward", "cancel-tcpip-forward", CUSTOM, KEEPALIVE, PROOF, HOOKED }.Select(name => new RequestTaker(this, name))];
		}

		public async Task WaitForAsync(string request, CancellationToken cancellationToken = default)
		{
			while (!_requests.Contains(request))
			{
				await Task.Delay(5, cancellationToken);
			}
		}

		public async Task WaitForChannelsAsync(int count, CancellationToken cancellationToken = default)
		{
			while (_channels.Count < count)
			{
				await Task.Delay(5, cancellationToken);
			}
		}

		private sealed class ChannelTaker(Served served, string type) : ISshChannelHandler
		{
			public string ChannelType => type;

			public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
			{
				served._channels.Enqueue(type);
				ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken);
				await channel.Closed.WaitAsync(cancellationToken);
			}
		}

		private sealed class RequestTaker(Served served, string name) : ISshGlobalRequestHandler
		{
			public string RequestName => name;

			public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
			{
				served._requests.Enqueue(name);

				// A refused proof records nothing in the store.
				return ValueTask.FromResult(new SshRequestReply(name != PROOF, default));
			}
		}
	}
}
