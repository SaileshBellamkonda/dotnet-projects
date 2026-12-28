// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Admin.Doubles;

/// <summary>What a server is set up with, at its start and at a reload.</summary>
internal sealed record ServerConfiguration
{
	public required SshEcdsaPrivateKey HostKey { get; init; }

	public Func<SshAuthorizationRequest, bool>? Denies { get; init; }

	/// <summary>Gets whether the server is separated; <see langword="null"/> for what the test run asks.</summary>
	public bool? Separated { get; init; }

	/// <summary>Gets what is set up after everything else.</summary>
	public Action<ISshServerBuilder>? Extra { get; init; }
}

internal sealed record AdminSettings
{
	/// <summary>Gets whether an authorizer is selected.</summary>
	public bool Authorizer { get; init; } = true;

	public Action<SshServerAdministrationOptions>? Options { get; init; }

	public ISshAdministrationTransport? Transport { get; init; }

	public TimeProvider? TimeProvider { get; init; }

	/// <summary>Gets whether the server starts separated; <see langword="null"/> for what the test run asks.</summary>
	public bool? Separated { get; init; }

	/// <summary>Gets what the start and every reload set up besides.</summary>
	public Action<ISshServerBuilder>? Extra { get; init; }
}

/// <summary>One session of a client: its connection, its channel and the program the server started.</summary>
internal sealed record Session(ISshConnection Connection, ISshChannel Channel, ScriptedProgram Program, string Id);

/// <summary>A server with administration, and clients connected to it in memory.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class AdminHost : IAsyncDisposable
{
	public const string OWNER = "tests";
	private const string PASSWORD = "correct-horse";

	private readonly AdminSettings _settings;
	private readonly ServiceProvider _server;
	private readonly ConcurrentDictionary<SshEcdsaPrivateKey, ServiceProvider> _clients = new();
	private readonly ConcurrentQueue<ISshConnection> _connections = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host keys own the keys they are given.")]
	private AdminHost(AdminSettings settings)
	{
		_settings = settings;
		HostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		NewHostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		Next = new ServerConfiguration { HostKey = HostKey, Separated = settings.Separated };

		ServiceCollection services = new();

		if (settings.TimeProvider is not null)
		{
			services.AddSingleton(settings.TimeProvider);
		}

		Configure(services.AddSshServer(), Next);
		_server = services.BuildServiceProvider();
	}

	/// <summary>Gets the host key the server starts with.</summary>
	public SshEcdsaPrivateKey HostKey { get; }

	/// <summary>Gets another host key, for a reload.</summary>
	public SshEcdsaPrivateKey NewHostKey { get; }

	/// <summary>Gets or sets what the next reload reads.</summary>
	public ServerConfiguration Next { get; set; }

	public Listener Listener { get; } = new();

	public ScriptedPrograms Programs { get; } = new();

	public WatchRules Watching { get; } = new();

	public RecordingSink Audit { get; } = new();

	public ISshServerAdministration Administration => _server.GetRequiredService<ISshServerAdministration>();

	/// <summary>Gets the server's hosted services.</summary>
	public IReadOnlyList<IHostedService> Services => [.. _server.GetServices<IHostedService>()];

	public ISshServerConnections Connections => _server.GetRequiredService<ISshServerConnections>();

	public static async Task<AdminHost> StartAsync(CancellationToken cancellationToken, AdminSettings? settings = null)
	{
		AdminHost host = new(settings ?? new AdminSettings());
		await host.StartServicesAsync(cancellationToken);

		return host;
	}

	/// <summary>Makes a server that is not started yet.</summary>
	public static AdminHost Create(AdminSettings settings) => new(settings);

	public async Task StartServicesAsync(CancellationToken cancellationToken)
	{
		_server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	/// <summary>Connects a client that trusts <paramref name="trusted"/>, the host key of the start by default.</summary>
	public async ValueTask<ISshConnection> ConnectAsync(string user, CancellationToken cancellationToken, SshEcdsaPrivateKey? trusted = null, ISshPasswordProvider? password = null)
	{
		ServiceProvider client = _clients.GetOrAdd(trusted ?? HostKey, BuildClient);
		ISshConnection connection = await client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = user,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(password ?? new FixedPassword(PASSWORD))] },
			},
			cancellationToken);
		_connections.Enqueue(connection);

		return connection;
	}

	/// <summary>Gives the password of every user, after <paramref name="gate"/>.</summary>
	public static FixedPassword PasswordAfter(Task gate) => new(PASSWORD, gate);

	/// <summary>Connects <paramref name="user"/> and starts a shell.</summary>
	public async Task<Session> OpenShellAsync(string user, CancellationToken cancellationToken)
	{
		ISshConnection connection = await ConnectAsync(user, cancellationToken);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), cancellationToken));
		ScriptedProgram program = await Programs.NextAsync(cancellationToken);
		string id = Connections.List().Single(item => item.User?.UserName == user).ConnectionId;

		return new Session(connection, channel, program, id);
	}

	/// <summary>Runs a command on a new channel and says whether the server allowed it.</summary>
	public static async Task<bool> ExecAsync(ISshConnection connection, CancellationToken cancellationToken)
	{
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		return await channel.SendRequestAsync(SshSessionRequests.Command("status"), cancellationToken);
	}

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
			foreach (ISshConnection connection in _connections)
			{
				await connection.DisposeAsync();
			}

			foreach (ServiceProvider client in _clients.Values)
			{
				await client.DisposeAsync();
			}

			await _server.DisposeAsync();
			await Listener.DisposeAsync();
			HostKey.Dispose();
			NewHostKey.Dispose();
		}
	}

	private void Configure(ISshServerBuilder server, ServerConfiguration configuration)
	{
		Policy policy = new(configuration.Denies);
		server.UseListener(OWNER, Listener);
		server.UsePasswordVerifier(OWNER, new AnyUserPassword(PASSWORD));
		server.AddAuthorizationPolicy(OWNER, "test", policy);
		server.AddHostKey(OWNER, "test", configuration.HostKey);
		server.UseShellHandler(OWNER, Programs);
		server.UseCommandHandler(OWNER, Programs);
		server.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", Audit));
		server.AddAdministration(OWNER, options =>
		{
			options.Reconfigure = builder => Configure(builder, Next);
			_settings.Options?.Invoke(options);
		});
		server.UseSessionWatchPolicy(OWNER, Watching);

		if (_settings.Authorizer)
		{
			server.UseAdministrationAuthorizer(OWNER, new OnlyOps());
		}

		if (_settings.Transport is { } transport)
		{
			server.AddAdministrationTransport(OWNER, "test", transport);
		}

		_settings.Extra?.Invoke(server);
		configuration.Extra?.Invoke(server);

		if (configuration.Separated ?? SeparatedTestServers.Asked)
		{
			SeparatedTestServers.Separate(server.Services);
		}
	}

	private ServiceProvider BuildClient(SshEcdsaPrivateKey trusted)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, Listener));
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(
			OWNER,
			new TrustedHost(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = trusted.PublicKey })));

		return services.BuildServiceProvider();
	}
}
