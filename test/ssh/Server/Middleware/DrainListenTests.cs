// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Threading.Channels;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.TestKit;
using GoldBull.Ssh.Tunnels.Tcp;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>A draining server listens for nothing more, and keeps what it listens on.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DrainListenTests : IDisposable
{
	private const string SOCKET = "/run/contoso.sock";
	private const string DENIED_TCP = "policy-decision/forward-listen 192.0.2.80:8022 Denied";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public DrainListenTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWFIX-001")]
	public async Task NoListenWhileDraining()
	{
		Assert.SkipWhen(SeparatedTestServers.Asked, "The network process has no protocol of this test's; the separated case has its own test.");

		UnixSocket socket = new();
		await using PinnedServer server = await PinnedServer.StartAsync(builder => builder.ConfigureForwarding(forwarding =>
		{
			_ = forwarding.AddForwardingProtocol(ServerHost.OWNER, socket);
			_ = forwarding.AddForwardingListenerFactory(ServerHost.OWNER, socket);
		}), cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.RequireApproval;
		await server.DrainAsync(Token);

		Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));
		SshRequestReply reply = await client.Connection.SendGlobalRequestAsync(
			new SshRequest(socket.ListenRequestName, new PeerDataWriter().WriteString(SOCKET).ToArray(), WantReply: true),
			Token);

		Assert.False(reply.Succeeded);
		Assert.Equal([DENIED_TCP, $"policy-decision/forward-listen {SOCKET} Denied"], server.Trail.All);
		Assert.Equal(0, socket.Listened);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-002")]
	public async Task NoListenWhileDraining_SeparatedMode()
	{
		await using PinnedServer server = await PinnedServer.StartAsync(static builder => SeparatedTestServers.Separate(builder.Services), cancellationToken: Token);
		ClientPeer client = await server.LoginAsync(Token);
		await server.DrainAsync(Token);

		Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));

		Assert.Equal([DENIED_TCP], server.Trail.All);
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-003")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ListenersSurviveADrain(bool separated)
	{
		QueuedListeners listeners = new();
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			builder.ConfigureForwarding(forwarding => forwarding
				.RemoveForwardingListenerFactory(ServerHost.OWNER, "tcpip")
				.AddForwardingListenerFactory(ServerHost.OWNER, listeners));

			if (separated)
			{
				SeparatedTestServers.Separate(builder.Services);
			}
		}, cancellationToken: Token);
		ServiceCollection services = new();
		ISshClientBuilder clients = services.AddSshClient();
		QueueConnector connector = new(server.Host.Listener);
		NotedTargets targets = new();
		clients.ConfigureTransport(transport => transport.UseCarrierConnector(ServerHost.OWNER, connector));
		clients.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, new OneHost(server.Host.HostKey)));
		clients.ConfigureForwarding(forwarding => forwarding
			.AddTcpForwarding(ServerHost.OWNER)
			.RemoveForwardingConnector(ServerHost.OWNER, "tcpip")
			.AddForwardingConnector(ServerHost.OWNER, targets));
		await using ServiceProvider provider = services.BuildServiceProvider();
		await using ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = ClientPeer.USER,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new OnePassword())] },
			},
			Token);
		await using ISshRemoteForwarding forwarding = await ((ISshRemoteForwardingConnection)connection).ForwardRemoteAsync(
			"tcpip",
			new SshForwardingEndpoint("192.0.2.80", 8022),
			new SshForwardingEndpoint("127.0.0.1", 80),
			Token);
		await server.DrainAsync(Token);

		listeners.Offer();

		Assert.Equal(80, (await targets.ConnectedAsync(Token)).Port);
		Assert.True((await connection.SendGlobalRequestAsync(
			new SshRequest("cancel-tcpip-forward", new PeerDataWriter().WriteString("192.0.2.80").WriteUInt32(8022).ToArray(), WantReply: true),
			Token)).Succeeded);
	}

	// Listening on a Unix socket, as an application could add it.
	private sealed class UnixSocket : ISshForwardingProtocol, ISshForwardingListenerFactory
	{
		private int _listened;

		public string Name => "streamlocal";

		public string ProtocolName => Name;

		public int Listened => Volatile.Read(ref _listened);

		public string DirectChannelType => "direct-streamlocal@openssh.com";

		public string ForwardedChannelType => "forwarded-streamlocal@openssh.com";

		public string ListenRequestName => "streamlocal-forward@openssh.com";

		public string CancelRequestName => "cancel-streamlocal-forward@openssh.com";

		public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => default;

		public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => default;

		public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => default;

		public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => new(new PeerDataReader(data.ToArray()).ReadText(), 0);

		public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => default;

		public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => default;

		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _listened);

			throw new IOException("The test listens on no socket.");
		}
	}

	// A listener that takes a connection when the test offers one.
	private sealed class QueuedListeners : ISshForwardingListenerFactory, ISshForwardingListener
	{
		private readonly Channel<ISshForwardedConnection> _accepted = Channel.CreateUnbounded<ISshForwardedConnection>();

		public string ProtocolName => "tcpip";

		public SshForwardingEndpoint Binding { get; private set; }

		public void Offer() => _accepted.Writer.TryWrite(new NotedConnection());

		public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
		{
			Binding = binding;

			return ValueTask.FromResult<ISshForwardingListener>(this);
		}

		public ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default) =>
			_accepted.Reader.ReadAsync(cancellationToken);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class NotedTargets : ISshForwardingConnector
	{
		private readonly TaskCompletionSource<SshForwardingEndpoint> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string ProtocolName => "tcpip";

		public Task<SshForwardingEndpoint> ConnectedAsync(CancellationToken cancellationToken = default) => _connected.Task.WaitAsync(cancellationToken);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes what it is given.")]
		public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
		{
			_connected.TrySetResult(target);

			return ValueTask.FromResult<ISshForwardedConnection>(new NotedConnection());
		}
	}

	private sealed class QueueConnector(QueueListener listener) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshCarrier>(listener.Connect(PinnedServer.Source));
	}

	private sealed class OnePassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(ServerHost.PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class OneHost(SshPublicKey key) : ISshKnownHostStore
	{
		public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([new SshKnownHost { HostName = hostName, Port = port, Kind = SshKnownHostKind.Trusted, Key = key }]);

		public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
