// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Tunnels.Tcp;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// Everything a server asked and recorded, in the order it happened: the questions to the policies and the approver, the
/// audit events and what the handlers and the forwarding did.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class Trail : ISshAuditSink, ISshAuthorizationPolicy, ISshForwardingPolicy, ISshApprover
{
	private readonly ConcurrentQueue<(bool Event, string Text)> _entries = new();

	public Func<SshAuthorizationRequest, SshAuthorizationDecision> Decides { get; set; } = static _ => SshAuthorizationDecision.Allow;

	public Func<SshForwardingContext, SshForwardingDecision> Forwards { get; set; } = static _ => SshForwardingDecision.Allow;

	public bool Approves { get; set; } = true;

	/// <summary>Gets or sets which audit events the sink fails to take.</summary>
	public Func<SshAuditEvent, bool>? Rejects { get; set; }

	/// <summary>Gets everything, in order.</summary>
	public IReadOnlyList<string> All => [.. _entries.Select(static entry => entry.Text)];

	/// <summary>Gets the audit events alone, in order.</summary>
	public IReadOnlyList<string> Events => [.. _entries.Where(static entry => entry.Event).Select(static entry => entry.Text)];

	/// <summary>Gets the events as they were written.</summary>
	public ConcurrentQueue<SshAuditEvent> Written { get; } = new();

	public void Note(string text) => _entries.Enqueue((false, text));

	public void Clear() => _entries.Clear();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		if (Rejects?.Invoke(auditEvent) == true)
		{
			throw new IOException("The sink cannot write.");
		}

		_entries.Enqueue((true, Describe(auditEvent)));
		Written.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		Note("asked " + Describe(request));

		return ValueTask.FromResult(Decides(request));
	}

	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
	{
		Note($"asked forwarding {(context.Operation == SshForwardingOperation.Listen ? "listen" : "connect")} {context.Endpoint.Address}:{context.Endpoint.Port}");

		return ValueTask.FromResult(Forwards(context));
	}

	public ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
	{
		Note("asked approver");

		return ValueTask.FromResult(new SshApproval { Approved = Approves, Approver = "boss" });
	}

	/// <summary>Gets what a test compares of an event: its type, action, target and an outcome other than success.</summary>
	public static string Describe(SshAuditEvent auditEvent) =>
		auditEvent.Type
		+ (auditEvent.Action is null ? "" : "/" + auditEvent.Action)
		+ (auditEvent.Target is null ? "" : " " + auditEvent.Target)
		+ (auditEvent.Outcome == SshAuditOutcome.Success ? "" : " " + auditEvent.Outcome);

	private static string Describe(SshAuthorizationRequest request) => request.Kind switch
	{
		SshAuthorizationKind.Login => "login",
		SshAuthorizationKind.ChannelOpen => "open " + request.ChannelType,
		SshAuthorizationKind.GlobalRequest => "global " + request.RequestName,
		_ => request.RequestName + (request.Target is null ? "" : " " + request.Target),
	};
}

/// <summary>A forwarding network that reaches nothing and notes what it is asked to dial, listen on or resolve.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class NotedForwarding(Trail trail) : ISshForwardingConnector, ISshForwardingListenerFactory, ISshNameResolver
{
	public string ProtocolName => "tcpip";

	/// <summary>Gets the connections handed out, in order.</summary>
	public ConcurrentQueue<NotedConnection> Dialled { get; } = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it is given.")]
	public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
	{
		trail.Note("dialled " + target.Port);
		NotedConnection connection = new();
		Dialled.Enqueue(connection);

		return ValueTask.FromResult<ISshForwardedConnection>(connection);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it is given.")]
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default)
	{
		trail.Note("listened " + binding.Port);

		return ValueTask.FromResult<ISshForwardingListener>(new Listening(binding));
	}

	public ValueTask<IReadOnlyList<IPAddress>> ResolveAsync(string name, CancellationToken cancellationToken = default)
	{
		trail.Note("resolved " + name);

		return ValueTask.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("192.0.2.80")]);
	}

	private sealed class Listening(SshForwardingEndpoint binding) : ISshForwardingListener
	{
		public SshForwardingEndpoint Binding => binding;

		public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken);

			throw new InvalidOperationException("Nothing connects.");
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}

/// <summary>A target that says nothing until it is disposed.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class NotedConnection : Stream, ISshForwardedConnection
{
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Task Disposed => _disposed.Task;

	public SshForwardingEndpoint? Originator => null;

	public Stream Stream => this;

	public override bool CanRead => true;

	public override bool CanWrite => true;

	public override bool CanSeek => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		await _disposed.Task.WaitAsync(cancellationToken);

		return 0;
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override void Flush()
	{
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public override ValueTask DisposeAsync()
	{
		_ = _disposed.TrySetResult();

		return base.DisposeAsync();
	}
}

/// <summary>
/// A <see cref="ServerHost"/> with one <see cref="Trail"/> as its only policy, forwarding policy, approver and audit sink,
/// a shell and command handler, TCP forwarding over <see cref="NotedForwarding"/> and public key logins.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class PinnedServer : IAsyncDisposable
{
	private readonly List<IAsyncDisposable> _owned = [];
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly SshEcdsaPrivateKey _userKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly CancellationTokenSource _drain = new();
	private ServiceProvider? _clients;
	private Task _draining = Task.CompletedTask;
	private IServiceProvider? _services;

	private PinnedServer()
	{
		Network = new NotedForwarding(Trail);
	}

	public Trail Trail { get; } = new();

	public SessionHandlers Handlers { get; } = new();

	public NotedForwarding Network { get; }

	public ManualTimeProvider Time { get; } = new();

	/// <summary>Gets or sets the attributes every accepted key gets.</summary>
	public IReadOnlyList<SshAuthorizedKeyOption> KeyAttributes { get; set; } = [];

	public ServerHost Host { get; private set; } = null!;

	/// <summary>Gets the address a client of the tests connects from.</summary>
	public static IPEndPoint Source { get; } = new(IPAddress.Parse("192.0.2.1"), 50000);

	/// <summary>Makes and starts a server.</summary>
	/// <param name="configure">Further set-up.</param>
	/// <param name="programs">Whether the server has a shell and command handler.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the start.</param>
	public static async Task<PinnedServer> StartAsync(
		Action<ISshServerBuilder>? configure = null,
		bool programs = true,
		CancellationToken cancellationToken = default)
	{
		PinnedServer server = new();
		server.Host = new ServerHost(
			builder =>
			{
				builder.UsePasswordVerifier(ServerHost.OWNER, new ServerHost.AnyUserPassword());
				builder.UsePublicKeyVerifier(ServerHost.OWNER, new AnyKey(server));
				builder.AddAuthorizationPolicy(ServerHost.OWNER, "trail", server.Trail);
				builder.ConfigureGovernance(governance => governance.AddAuditSink(ServerHost.OWNER, "trail", server.Trail));
				builder.UseApprover(ServerHost.OWNER, server.Trail);
				builder.ConfigureForwarding(forwarding =>
				{
					_ = forwarding.AddTcpForwarding(ServerHost.OWNER);
					_ = forwarding.AddForwardingPolicy(ServerHost.OWNER, "trail", server.Trail);
					_ = forwarding.RemoveForwardingConnector(ServerHost.OWNER, "tcpip").AddForwardingConnector(ServerHost.OWNER, server.Network);
					_ = forwarding.RemoveForwardingListenerFactory(ServerHost.OWNER, "tcpip").AddForwardingListenerFactory(ServerHost.OWNER, server.Network);
					_ = forwarding.UseForwardingNameResolver(ServerHost.OWNER, server.Network);
				});

				if (programs)
				{
					builder.UseShellHandler(ServerHost.OWNER, server.Handlers).UseCommandHandler(ServerHost.OWNER, server.Handlers);
				}

				// The only way to the services of a host that keeps them to itself.
				builder.Services.AddSingleton<IHostedService>(services =>
				{
					server._services = services;

					return new Idle();
				});

				configure?.Invoke(builder);
			},
			server.Time,
			withDefaults: false,
			withCommands: false);
		await server.Host.StartServicesAsync(cancellationToken);

		return server;
	}

	/// <summary>Logs in with a password and forgets what the login left in the trail.</summary>
	public async Task<ClientPeer> LoginAsync(CancellationToken cancellationToken = default)
	{
		ClientPeer client = await ClientPeer.LoginAsync(Host.Listener.Connect(Source), cancellationToken);
		_owned.Add(client);
		Trail.Clear();

		return client;
	}

	/// <summary>Logs in with a key that has these attributes and forgets what the login left in the trail.</summary>
	public async Task<ClientPeer> LoginWithKeyAsync((string Name, string Value)[] attributes, CancellationToken cancellationToken = default)
	{
		KeyAttributes = Options(attributes);
		ClientPeer client = await ClientPeer.HandshakeAsync(Host.Listener.Connect(Source), cancellationToken);
		_owned.Add(client);
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await client.PublicKeyAsync(ClientPeer.USER, _key, cancellationToken)).Number);
		client.StartConnection();
		Trail.Clear();

		return client;
	}

	/// <summary>
	/// Connects the library's client, which can carry a resumed session, with a password or with a key that has these
	/// attributes, and gives the carrier, which a test aborts to lose the transport.
	/// </summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it is given.")]
	public async Task<(ISshConnection Connection, InMemoryCarrier Carrier)> ResumingAsync(
		(string Name, string Value)[]? attributes = null,
		CancellationToken cancellationToken = default)
	{
		Connector connector = new(Host.Listener);
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport =>
		{
			transport.UseCarrierConnector(ServerHost.OWNER, connector);
			transport.AddExtension(ServerHost.OWNER, new ResumeAnnouncement());
		});
		builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, new OneHost(Host.HostKey)));
		ServiceProvider provider = services.BuildServiceProvider();
		_clients = provider;
		ISshClientAuthenticationMethod method = new SshPasswordAuthenticationMethod(new OnePassword());

		if (attributes is { Length: > 0 })
		{
			KeyAttributes = Options(attributes);
			method = new SshPublicKeyAuthenticationMethod(_userKey);
		}

		ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = ClientPeer.USER,
				Credentials = new SshCredentialSet { Methods = [method] },
			},
			cancellationToken);
		_owned.Add(connection);
		_owned.Add(provider);

		return (connection, connector.Last!);
	}

	/// <summary>Starts a drain, which lasts as long as a connection is open, and waits until it refuses.</summary>
	public async Task DrainAsync(CancellationToken cancellationToken = default)
	{
		_draining = _services!.GetRequiredService<ISshServerControl>().DrainAsync(_drain.Token);
		await Host.Listener.Disposed.WaitAsync(cancellationToken);
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable owned in _owned)
		{
			await owned.DisposeAsync();
		}

		await _drain.CancelAsync();
		await _draining.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await Host.DisposeAsync();

		if (_clients is not null)
		{
			await _clients.DisposeAsync();
		}

		_key.Dispose();
		_userKey.Dispose();
		_drain.Dispose();
	}

	private static SshAuthorizedKeyOption[] Options((string Name, string Value)[] attributes) =>
		[.. attributes.Select(static attribute => new SshAuthorizedKeyOption(attribute.Name, attribute.Value, IsCritical: true))];

	private sealed class AnyKey(PinnedServer server) : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true, Options = server.KeyAttributes });
	}

	private sealed class Idle : IHostedService
	{
		public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}

	private sealed class Connector(QueueListener listener) : ISshCarrierConnector
	{
		public InMemoryCarrier? Last { get; private set; }

		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			Last = listener.Connect(Source);

			return ValueTask.FromResult<ISshCarrier>(Last);
		}
	}

	private sealed class ResumeAnnouncement : ISshExtension
	{
		public string Name => SshResumeNames.EXTENSION;

		public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => "1"u8.ToArray();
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

/// <summary>The requests of RFC 4254 that the tests send as bytes.</summary>
/// <remarks>Specification: RFC 4254 sections 7.1 and 7.2.</remarks>
internal static class Forward
{
	/// <summary>Opens a direct-tcpip channel to a host and a port.</summary>
	public static async Task<ISshChannel> ConnectAsync(
		ISshConnection connection,
		string host = "192.0.2.80",
		uint port = 8080,
		CancellationToken cancellationToken = default) =>
		await connection.OpenChannelAsync(
			"direct-tcpip",
			new SshChannelOptions { Data = new PeerDataWriter().WriteString(host).WriteUInt32(port).WriteString("127.0.0.1").WriteUInt32(50000).ToArray() },
			cancellationToken);

	/// <summary>Asks the server to listen on a port of an address.</summary>
	public static async Task<bool> ListenAsync(ISshConnection connection, uint port = 8022, CancellationToken cancellationToken = default) =>
		(await connection.SendGlobalRequestAsync(
			new SshRequest("tcpip-forward", new PeerDataWriter().WriteString("192.0.2.80").WriteUInt32(port).ToArray(), WantReply: true),
			cancellationToken)).Succeeded;
}
