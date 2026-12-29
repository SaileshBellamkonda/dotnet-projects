// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Terminal.Doubles;

/// <summary>What a test changes of the server.</summary>
internal sealed record TerminalSettings
{
	/// <summary>Gets whether the terminal handler is installed.</summary>
	public bool Install { get; init; } = true;

	public Action<SshTerminalOptions>? Terminal { get; init; }

	public Action<ISshServerBuilder>? Server { get; init; }
}

/// <summary>A server that runs programs, and the client library connected to it in memory.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class TerminalHost : IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string USER = "alice";
	private const string PASSWORD = "correct-horse";

	private readonly Listener _listener = new();
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;
	private readonly SshSessionClient _sessions = new();
	private readonly List<ISshConnection> _connections = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private TerminalHost(TerminalSettings settings)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection services = new();
		services.AddSingleton<ILoggerFactory>(new Loggers(Log));
		ISshServerBuilder server = services.AddSshServer();
		server.UseListener(OWNER, _listener);
		server.UsePasswordVerifier(OWNER, new OnePassword());
		server.AddAuthorizationPolicy(OWNER, "test", new AllowAll());
		server.AddHostKey(OWNER, "test", _hostKey);

		if (settings.Install)
		{
			server.UseTerminalHandler(OWNER, settings.Terminal);
		}

		settings.Server?.Invoke(server);
		SeparatedTestServers.SeparateWhenAsked(services);
		_server = services.BuildServiceProvider();

		ServiceCollection clients = new();
		ISshClientBuilder client = clients.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, _listener));
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(
			OWNER,
			new TrustedHost(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = _hostKey.PublicKey })));
		_client = clients.BuildServiceProvider();
	}

	/// <summary>Gets everything the server logged.</summary>
	public RecordingLogger Log { get; } = new();

	public static async Task<TerminalHost> StartAsync(TerminalSettings settings, CancellationToken cancellationToken)
	{
		TerminalHost host = new(settings);
		host._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return host;
	}

	public async ValueTask<ISshConnection> ConnectAsync(CancellationToken cancellationToken)
	{
		ISshConnection connection = await _client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = USER,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new FixedPassword())] },
			},
			cancellationToken);
		_connections.Add(connection);

		return connection;
	}

	public async ValueTask<ISshChannel> OpenAsync(CancellationToken cancellationToken)
	{
		ISshConnection connection = await ConnectAsync(cancellationToken);

		return await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
	}

	public async ValueTask<ISshRemoteProgram> ShellAsync(SshSessionRequest? request, CancellationToken cancellationToken) =>
		await _sessions.StartShellAsync(await OpenAsync(cancellationToken), request, cancellationToken);

	public async ValueTask<ISshRemoteProgram> CommandAsync(string command, SshSessionRequest? request, CancellationToken cancellationToken) =>
		await _sessions.StartCommandAsync(await OpenAsync(cancellationToken), command, request, cancellationToken);

	/// <summary>Cuts every carrier, as a lost network does.</summary>
	public void Drop() => _listener.Abort();

	/// <summary>Stops the server; the token ends the time programs get to finish.</summary>
	public async Task StopAsync(CancellationToken cancellationToken)
	{
		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(cancellationToken);
		}
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			await StopAsync(new CancellationToken(canceled: true));
		}
		finally
		{
			foreach (ISshConnection connection in _connections)
			{
				await connection.DisposeAsync();
			}

			await _client.DisposeAsync();
			await _server.DisposeAsync();
			await _listener.DisposeAsync();
			_hostKey.Dispose();
		}
	}

	private sealed class Listener : ISshServerListener, ISshServerListenerFactory, ISshCarrierConnector
	{
		private readonly Channel<InMemoryCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();
		private readonly ConcurrentQueue<InMemoryCarrier> _clients = new();

		public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

		public void Abort()
		{
			foreach (InMemoryCarrier client in _clients)
			{
				client.Abort();
			}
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
				throw new ObjectDisposedException(nameof(Listener));
			}
		}

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
				clientEndPoint: new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
				serverEndPoint: LocalEndPoint);
			_clients.Enqueue(client);
			_queue.Writer.TryWrite(server);

			return ValueTask.FromResult<ISshCarrier>(client);
		}

		public ValueTask DisposeAsync()
		{
			_queue.Writer.TryComplete();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class Loggers(ILogger logger) : ILoggerFactory
	{
		private readonly ILogger _logger = logger;

		public ILogger CreateLogger(string categoryName) => _logger;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public void Dispose()
		{
		}
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class AllowAll : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class FixedPassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class TrustedHost(SshKnownHost entry) : ISshKnownHostStore
	{
		private readonly SshKnownHost _entry = entry;

		public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([_entry]);

		public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
