// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Buffers;
using System.Collections.Concurrent;
using System.Text;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Tunnels.Tcp;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>A forwarding a caller asks for with a global request of its own is recorded as one the client asks for.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GlobalForwardAuditTests : IDisposable
{
	private const string ADDRESS = "192.0.2.80";
	private const int PORT = 8022;
	private const string SOCKET = "/run/contoso.sock";
	private const string STREAMLOCAL = "streamlocal-forward@openssh.com";
	private const string CUSTOM = "custom@tests.invalid";
	private const string KEEPALIVE = "keepalive@gold-bull.in";
	private const string PROOF = "hostkeys-prove-00@openssh.com";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public GlobalForwardAuditTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[Trait("Case", "TC-MWFIX-019")]
	[InlineData("tcpip-forward", false)]
	[InlineData("tcpip-forward", true)]
	[InlineData(STREAMLOCAL, true)]
	public async Task DirectForwardingRequest_IsRecorded(string name, bool registered)
	{
		Sink sink = new();
		Received received = new("tcpip-forward", STREAMLOCAL);
		await using ServingServer server = new(received.Configure);
		await using TestClient client = Client(server, sink, registered ? static builder => AddProtocols(builder) : null);
		await using ISshConnection connection = await ConnectAsync(client, Token);

		Assert.True((await connection.SendGlobalRequestAsync(Request(name), Token)).Succeeded);

		string target = name == STREAMLOCAL ? SOCKET + ":0" : ADDRESS + ":" + PORT;
		SshAuditEvent listen = Assert.Single(sink.Listens);
		Assert.Equal((SshAuditOutcome.Success, target), (listen.Outcome, listen.Target));
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-019")]
	public async Task DirectForwardingRequest_LeavesTheEventOfAForwardRemote()
	{
		Sink sink = new();
		Received received = new("tcpip-forward");
		await using ServingServer server = new(received.Configure);
		await using TestClient client = Client(server, sink, static builder => AddTcp(builder));
		await using ISshConnection connection = await ConnectAsync(client, Token);

		await using ISshRemoteForwarding forwarding = await ForwardAsync(connection, Token);
		Assert.True((await connection.SendGlobalRequestAsync(Request("tcpip-forward"), Token)).Succeeded);

		Assert.Collection(
			sink.Listens,
			first => Assert.Equal(ADDRESS + ":" + PORT, first.Target),
			second => Assert.Equal(ADDRESS + ":" + PORT, second.Target));
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-020")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task UnrecordableDirectRequest_IsNotSent(bool registered)
	{
		Sink sink = new() { Rejects = SshAuditEventTypes.FORWARDING };
		Received received = new("tcpip-forward", CUSTOM);
		await using ServingServer server = new(received.Configure);
		await using TestClient client = Client(server, sink, registered ? static builder => AddTcp(builder) : null);
		await using ISshConnection connection = await ConnectAsync(client, Token);

		await Assert.ThrowsAsync<SshException>(async () => await connection.SendGlobalRequestAsync(Request("tcpip-forward"), Token));

		// Requests arrive in order, so what comes after proves that nothing came before.
		_ = await connection.SendGlobalRequestAsync(new SshRequest(CUSTOM, default, WantReply: true), Token);
		Assert.Equal([CUSTOM], received.Names);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-021")]
	public async Task OtherGlobalRequests_AreNotRecorded()
	{
		Sink sink = new();
		Received received = new("tcpip-forward", "cancel-tcpip-forward", CUSTOM, KEEPALIVE, PROOF);
		await using ServingServer server = new(received.Configure);
		await using TestClient client = Client(server, sink, static builder =>
		{
			AddTcp(builder);
			builder.AddHostKeyRotation(TestClient.OWNER);
			builder.UpdateKeepaliveOptions(TestClient.OWNER, static options => options.Interval = TimeSpan.FromMilliseconds(20));
		});
		await using ISshConnection connection = await ConnectAsync(client, Token);
		SshConnection served = await server.ConnectionAsync(0, Token);

		// A key the client does not know yet makes it ask for a proof.
		_ = await served.SendGlobalRequestAsync(
			new SshRequest("hostkeys-00@openssh.com", Strings(server.Server.OtherKey().Blob.Span), WantReply: false),
			Token);
		await received.WaitForAsync(PROOF, Token);
		await received.WaitForAsync(KEEPALIVE, Token);
		_ = await connection.SendGlobalRequestAsync(Request("cancel-tcpip-forward"), Token);
		_ = await connection.SendGlobalRequestAsync(new SshRequest(CUSTOM, default, WantReply: true), Token);
		Assert.Empty(sink.Listens);

		await using ISshRemoteForwarding forwarding = await ForwardAsync(connection, Token);

		Assert.Single(sink.Listens);
	}

	private static void AddTcp(ISshClientBuilder builder) =>
		builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(TestClient.OWNER));

	private static void AddProtocols(ISshClientBuilder builder) =>
		builder.ConfigureForwarding(static forwarding =>
		{
			_ = forwarding.AddTcpForwarding(TestClient.OWNER);
			_ = forwarding.AddForwardingProtocol(TestClient.OWNER, new UnixSocket());
		});

	private static TestClient Client(ServingServer server, Sink sink, Action<ISshClientBuilder>? configure) => new(
		server.Connector,
		builder =>
		{
			builder.ConfigureAuthentication(authentication =>
				authentication.UseKnownHostStore(TestClient.OWNER, new MemoryKnownHostStore(server.Server.Entry())));
			builder.ConfigureGovernance(governance => governance.AddAuditSink(TestClient.OWNER, "test", sink));
			configure?.Invoke(builder);
		});

	private static async Task<ISshConnection> ConnectAsync(TestClient client, CancellationToken cancellationToken = default) =>
		await client.ConnectAsync(TestClient.Identity(), cancellationToken);

	private static async Task<ISshRemoteForwarding> ForwardAsync(ISshConnection connection, CancellationToken cancellationToken = default) =>
		await ((ISshRemoteForwardingConnection)connection).ForwardRemoteAsync(
			"tcpip",
			new SshForwardingEndpoint(ADDRESS, PORT),
			new SshForwardingEndpoint("127.0.0.1", 80),
			cancellationToken);

	private static SshRequest Request(string name) => new(
		name,
		name switch
		{
			STREAMLOCAL => Strings(Encoding.UTF8.GetBytes(SOCKET)),
			_ => Binding(),
		},
		WantReply: true);

	private static byte[] Strings(ReadOnlySpan<byte> value)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(value);

		return data.WrittenSpan.ToArray();
	}

	private static byte[] Binding()
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(Encoding.UTF8.GetBytes(ADDRESS));
		writer.WriteUInt32(PORT);

		return data.WrittenSpan.ToArray();
	}

	// Listening on a Unix socket, as an application could add it.
	private sealed class UnixSocket : ISshForwardingProtocol
	{
		public string Name => "streamlocal";

		public string DirectChannelType => "direct-streamlocal@openssh.com";

		public string ForwardedChannelType => "forwarded-streamlocal@openssh.com";

		public string ListenRequestName => STREAMLOCAL;

		public string CancelRequestName => "cancel-streamlocal-forward@openssh.com";

		public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => default;

		public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => default;

		public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => default;

		public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data)
		{
			SshDataReader reader = new(data);

			return new SshForwardingEndpoint(Encoding.UTF8.GetString(reader.ReadString()), 0);
		}

		public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => default;

		public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => default;
	}

	private sealed class Sink : ISshAuditSink
	{
		private readonly ConcurrentQueue<SshAuditEvent> _events = new();

		public string? Rejects { get; init; }

		public IReadOnlyList<SshAuditEvent> Listens =>
			[.. _events.Where(static item => item.Type == SshAuditEventTypes.FORWARDING && item.Action == "listen")];

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			if (auditEvent.Type == Rejects)
			{
				throw new IOException("The sink cannot write.");
			}

			_events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}
	}

	// The global requests a server takes, in the order they came.
	private sealed class Received(params string[] names)
	{
		private readonly ConcurrentQueue<string> _names = new();

		public IReadOnlyList<string> Names => [.. _names];

		public void Configure(SshConnectionOptions options) =>
			options.GlobalRequestHandlers = [.. names.Select(name => new Handler(name, _names))];

		public async Task WaitForAsync(string name, CancellationToken cancellationToken = default)
		{
			while (!_names.Contains(name))
			{
				await Task.Delay(5, cancellationToken);
			}
		}

		private sealed class Handler(string name, ConcurrentQueue<string> names) : ISshGlobalRequestHandler
		{
			public string RequestName => name;

			public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
			{
				names.Enqueue(request.Name);

				// A refused proof records nothing in the store.
				return ValueTask.FromResult(new SshRequestReply(request.Name != PROOF, default));
			}
		}
	}
}
