// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.TestKit.InMemory;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>
/// A running server with operating system accounts and clients that log in to it.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class LoginServer : ISshAuditRecorder, ISshAuthorizationPolicy, IAsyncDisposable
{
	private const string OWNER = "test";

	private readonly Action<ISshClientBuilder>? _client;
	private readonly string _hostName;
	private readonly InMemoryListener _listener = new();
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly ServiceProvider _server;
	private readonly ConcurrentQueue<IAsyncDisposable> _opened = new();

	private LoginServer(
		Action<SshOperatingSystemAccountOptions>? configure,
		bool administrators,
		ISshAccountPolicy? policy,
		Action<ISshServerBuilder>? more,
		string[] childOptions,
		Action<ISshClientBuilder>? client,
		string hostName)
	{
		_client = client;
		_hostName = hostName;
		ServiceCollection services = new();
		services.AddSingleton<ISshAuditRecorder>(this);
		_ = services.AddLogging(logging => logging.AddProvider(new Collected(Log)));

		if (policy is not null)
		{
			services.AddSingleton(policy);
		}

		ISshServerBuilder builder = services.AddSshServer();
		_ = builder.UseOperatingSystemAccounts(OWNER, configure);
		builder.UseListener(OWNER, _listener);
		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.AddAuthorizationPolicy(OWNER, "test", this);
		more?.Invoke(builder);
		_ = services.Configure<SshServerOptions>(options => (options.AllowAdministratorLogin, options.PumpInProcessCarriers) = (administrators, true));
		string host = Path.Combine(AppContext.BaseDirectory, "GoldBull.Ssh.SeparationHost" + (OperatingSystem.IsWindows() ? ".exe" : ""));
		_ = services.Configure<SshServerSeparationOptions>(options =>
			options.Command = new SshNetworkCommand(host, []) { Suffix = ["--accounts", .. childOptions] });
		_server = services.BuildServiceProvider();
	}

	/// <summary>Gets what changes the configuration of the running server.</summary>
	public ISshServerControl Control => _server.GetRequiredService<ISshServerControl>();

	/// <summary>Gets the users whose login was asked about, as the server decides about them.</summary>
	public ConcurrentQueue<SshAuthenticatedUser> Users { get; } = new();

	private ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	/// <summary>Gets the warnings and errors the server logged.</summary>
	public ConcurrentQueue<string> Log { get; } = new();

	/// <summary>Runs what a client does, and adds what the server logged and refused to a failure of it.</summary>
	public async Task<T> ExplainedAsync<T>(Func<Task<T>> act)
	{
		try
		{
			return await act();
		}
		catch (SshException exception)
		{
			// The server logs a moment after it answered.
			await Task.Delay(500, TestContext.Current.CancellationToken);

			throw new InvalidOperationException(
				$"{exception.Message} Server log: {string.Join(" | ", Log)} Refusals: {string.Join(" | ", Refusals())}", exception);
		}
	}

	public static async Task<LoginServer> StartAsync(
		Action<SshOperatingSystemAccountOptions>? configure = null,
		bool administrators = false,
		ISshAccountPolicy? policy = null,
		Action<ISshServerBuilder>? more = null,
		string[]? childOptions = null,
		Action<ISshClientBuilder>? client = null,
		string hostName = "server.example")
	{
		LoginServer server = new(configure, administrators, policy, more, childOptions ?? [], client, hostName);

		foreach (IHostedService service in server._server.GetServices<IHostedService>())
		{
			await service.StartAsync(TestContext.Current.CancellationToken);
		}

		return server;
	}

	public Task<IAsyncDisposable> PasswordAsync(string user, string password) =>
		ConnectAsync(user, new SshPasswordAuthenticationMethod(new Password(password)));

	public Task<IAsyncDisposable> KeyAsync(string user, SshEcdsaPrivateKey key) =>
		ConnectAsync(user, new SshPublicKeyAuthenticationMethod(key));

	/// <summary>Gets or sets a value that says whether the authorization policy refuses every login.</summary>
	public bool Refusing { get; set; }

	public Task<IAsyncDisposable> InteractiveAsync(string user) =>
		ConnectAsync(user, new SshKeyboardInteractiveAuthenticationMethod(new NoAnswers()));

	/// <summary>Gets whether an attempt of a user was recorded as passed, with more to pass.</summary>
	public bool PartiallyPassed(string user) =>
		Events.Any(one => one.Type == SshAuditEventTypes.AUTHENTICATION && one.Action == "partial" && one.UserName == user);

	/// <summary>Logs an account in with a client that resumes, and starts a shell that can be resumed.</summary>
	public async Task<ISshResumableSession> ResumableShellAsync(string user, string password)
	{
		ServiceProvider provider = ClientProvider(static client => client.AddSessionResume(OWNER));

		return await provider.GetRequiredService<ISshResumableClient>().StartShellAsync(
			Identity(user, new SshPasswordAuthenticationMethod(new Password(password))),
			cancellationToken: TestContext.Current.CancellationToken);
	}

	/// <summary>Sets a value that says whether the server is told no address of the clients, as behind a front end.</summary>
	public bool NamesNoClient { set => _listener.NamesNoClient = value; }

	/// <summary>Cuts every connection, as a lost network does.</summary>
	public void Cut() => _listener.Cut();

	/// <summary>Stops the server as a host does, which closes the connections it has.</summary>
	public async Task StopAsync()
	{
		using CancellationTokenSource drained = new(TimeSpan.FromMilliseconds(100));

		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(drained.Token);
		}
	}

	/// <summary>Gets the reasons the audit trail gives for logins that were refused after a credential passed.</summary>
	public IReadOnlyList<string> Refusals() =>
		[.. Events.Where(static one => one.Type == SshAuditEventTypes.POLICY_DECISION && one.Properties.ContainsKey("reason"))
			.Select(static one => one.Properties["reason"])];

	/// <summary>Gets the audit trail so far.</summary>
	public IReadOnlyList<SshAuditEvent> Trail() => [.. Events];

	public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);

		return new ValueTask<bool>(true);
	}

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default)
	{
		Users.Enqueue(request.User);

		return ValueTask.FromResult(Refusing ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);
	}

	public async ValueTask DisposeAsync()
	{
		while (_opened.TryDequeue(out IAsyncDisposable? one))
		{
			await one.DisposeAsync();
		}

		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _server.DisposeAsync();
		await _listener.DisposeAsync();
		_hostKey.Dispose();
	}

	public async Task<IAsyncDisposable> ConnectAsync(string user, ISshClientAuthenticationMethod method)
	{
		ServiceProvider provider = ClientProvider(_client);
		ISshConnection connection = await provider.GetRequiredService<ISshClient>()
			.ConnectAsync(Identity(user, method), TestContext.Current.CancellationToken);

		return connection;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Both are disposed with the server.")]
	private ServiceProvider ClientProvider(Action<ISshClientBuilder>? more)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, _listener));
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(
			OWNER,
			new Trusted(new SshKnownHost { HostName = _hostName, Port = 22, Kind = SshKnownHostKind.Trusted, Key = _hostKey.PublicKey })));
		more?.Invoke(client);
		ServiceProvider provider = services.BuildServiceProvider();
		_opened.Enqueue(provider);

		return provider;
	}

	private SshConnectionIdentity Identity(string user, ISshClientAuthenticationMethod method) => new()
	{
		HostName = _hostName,
		Port = 22,
		UserName = user,
		Credentials = new SshCredentialSet { Methods = [method] },
	};

	private sealed class Collected(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

		public void Log<TState>(
			LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (IsEnabled(logLevel))
			{
				lines.Enqueue(formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}

	private sealed class NoAnswers : ISshPromptHandler
	{
		public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<char[]>?>([]);
	}

	private sealed class Password(string value) : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(value.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}

	private sealed class Trusted(SshKnownHost entry) : ISshKnownHostStore
	{
		public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshKnownHost>>([entry]);

		public ValueTask AddAsync(SshKnownHost added, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RemoveAsync(SshKnownHost removed, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}

	private sealed class InMemoryListener : ISshServerListener, ISshServerListenerFactory, ISshCarrierConnector
	{
		private readonly Channel<InMemoryCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();
		private readonly ConcurrentQueue<InMemoryCarrier> _clients = new();

		public void Cut()
		{
			foreach (InMemoryCarrier client in _clients)
			{
				client.Abort();
			}
		}

		public bool NamesNoClient { get; set; }

		public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(this);

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				return await _queue.Reader.ReadAsync(cancellationToken);
			}
			catch (ChannelClosedException)
			{
				throw new ObjectDisposedException(nameof(InMemoryListener));
			}
		}

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
				clientEndPoint: NamesNoClient ? null : new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
				serverEndPoint: LocalEndPoint);

			_clients.Enqueue(client);

			return _queue.Writer.TryWrite(server)
				? ValueTask.FromResult<ISshCarrier>(client)
				: throw new IOException("Connection refused.");
		}

		public ValueTask DisposeAsync()
		{
			_ = _queue.Writer.TryComplete();

			return ValueTask.CompletedTask;
		}
	}
}
