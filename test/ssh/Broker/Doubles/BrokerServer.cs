// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Broker.Doubles;

/// <summary>A server in memory that counts what the broker does, and the client library that reaches it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class BrokerServer : ISshServerListener, ISshServerListenerFactory, ISshCarrierConnector, ISshPasswordVerifier, ISshAuthorizationPolicy, ISshCommandHandler, ISshKnownHostStore, IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string PASSWORD = "canary-password-4711";

	private readonly Channel<InMemoryCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;
	private int _authentications;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private BrokerServer()
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection services = new();
		ISshServerBuilder server = services.AddSshServer();
		server.UseListener(OWNER, this);
		server.UsePasswordVerifier(OWNER, this);
		server.AddAuthorizationPolicy(OWNER, "test", this);
		server.AddHostKey(OWNER, "test", _hostKey);
		server.UseCommandHandler(OWNER, this);
		_server = services.BuildServiceProvider();

		ServiceCollection clients = new();
		ISshClientBuilder client = clients.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, this));
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(OWNER, this));
		_client = clients.BuildServiceProvider();
	}

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Gets the library's client, which makes the broker's connections.</summary>
	public ISshClient Client => _client.GetRequiredService<ISshClient>();

	/// <summary>Gets the number of connections the server holds now.</summary>
	public int Connections => _server.GetRequiredService<ISshServerConnections>().List().Count;

	/// <summary>Gets the number of authentications so far.</summary>
	public int Authentications => Volatile.Read(ref _authentications);

	/// <summary>Gets the programs started, in their order.</summary>
	public ConcurrentQueue<ServerProgram> Programs { get; } = new();

	public static async Task<BrokerServer> StartAsync(CancellationToken cancellationToken)
	{
		BrokerServer server = new();
		server._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return server;
	}

	public async Task<ServerProgram> ProgramAsync(int index, CancellationToken cancellationToken)
	{
		while (Programs.Count <= index)
		{
			await Task.Delay(10, cancellationToken);
		}

		return Programs.ElementAt(index);
	}

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _queue.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(BrokerServer));
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
			serverEndPoint: LocalEndPoint);
		_queue.Writer.TryWrite(server);

		return ValueTask.FromResult<ISshCarrier>(client);
	}

	public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
	{
		Interlocked.Increment(ref _authentications);

		return ValueTask.FromResult(new SshPasswordVerification
		{
			Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
		});
	}

	public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(SshAuthorizationDecision.Allow);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		ServerProgram program = new(session, command);
		Programs.Enqueue(program);

		return ValueTask.FromResult<ISshSessionProgram>(program);
	}

	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([new SshKnownHost { HostName = hostName, Port = port, Kind = SshKnownHostKind.Trusted, Key = _hostKey.PublicKey }]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public async ValueTask DisposeAsync()
	{
		try
		{
			foreach (IHostedService service in _server.GetServices<IHostedService>())
			{
				await service.StopAsync(new CancellationToken(canceled: true));
			}
		}
		finally
		{
			_queue.Writer.TryComplete();
			await _client.DisposeAsync();
			await _server.DisposeAsync();
			_hostKey.Dispose();
		}
	}
}
