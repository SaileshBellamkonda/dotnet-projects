// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Sftp.Server;
using GoldBull.Ssh.Tunnels.Tcp;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Audit.Tests.Doubles;

/// <summary>What a test changes on the host.</summary>
internal sealed record AuditSettings
{
	/// <summary>Gets the sinks of the server.</summary>
	public IReadOnlyList<ISshAuditSink> Sinks { get; init; } = [];

	/// <summary>Gets a sink of the client.</summary>
	public ISshAuditSink? ClientSink { get; init; }

	public Action<SshAuditOptions>? Trail { get; init; }

	public Action<ISshServerBuilder>? Server { get; init; }

	public Action<ISshClientBuilder>? Client { get; init; }

	public Func<SshForwardingContext, bool>? DeniesForwarding { get; init; }

	public Func<SshAuthorizationRequest, bool>? Denies { get; init; }

	public string Password { get; init; } = AuditHost.PASSWORD;

	public TimeProvider? TimeProvider { get; init; }

	/// <summary>Gets whether the sinks of the server get the events without the trail.</summary>
	public bool WithoutTrail { get; init; }
}

/// <summary>A server with the audit trail and a client library that connects to it in memory.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class AuditHost : IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string USER = "alice";
	public const string PASSWORD = "correct-horse";

	private readonly InMemoryListener _listener = new();
	private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("audit-");
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private AuditHost(AuditSettings settings)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection services = new();

		if (settings.TimeProvider is not null)
		{
			services.AddSingleton(settings.TimeProvider);
		}

		Policy policy = new(settings.Denies, settings.DeniesForwarding);
		ISshServerBuilder server = services.AddSshServer();
		server.UseListener(OWNER, _listener);
		server.UsePasswordVerifier(OWNER, new SinglePassword(settings.Password));
		server.AddAuthorizationPolicy(OWNER, "test", policy);
		server.AddPathPolicy(OWNER, "test", policy);
		server.AddHostKey(OWNER, "test", _hostKey);
		server.UseCommandHandler(OWNER, Commands);
		server.ConfigureForwarding(forwarding =>
		{
			forwarding.AddTcpForwarding(OWNER);
			forwarding.AddForwardingPolicy(OWNER, "test", policy);
		});
		server.ConfigureChannels(channels =>
		{
			channels.AddSftpServer(OWNER, static options => options.Enabled = true);
			channels.UseSftpLocalFileSystem(OWNER, _root.FullName);
		});
		server.ConfigureGovernance(governance =>
		{
			if (!settings.WithoutTrail)
			{
				governance.AddAuditTrail(OWNER, settings.Trail);
			}

			for (int index = 0; index < settings.Sinks.Count; index++)
			{
				governance.AddAuditSink(OWNER, string.Create(CultureInfo.InvariantCulture, $"sink-{index}"), settings.Sinks[index]);
			}
		});
		settings.Server?.Invoke(server);
		_server = services.BuildServiceProvider();

		ServiceCollection clients = new();
		ISshClientBuilder client = clients.AddSshClient();
		client.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, _listener));
		client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(
			OWNER,
			new TrustedHost(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = _hostKey.PublicKey })));
		client.ConfigureChannels(static channels => channels.AddSftpClient(OWNER));
		clients.Configure<SshSftpClientOptions>(static options => options.Enabled = true);

		if (settings.ClientSink is { } sink)
		{
			client.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "client", sink));
		}

		settings.Client?.Invoke(client);
		_client = clients.BuildServiceProvider();
	}

	public Commands Commands { get; } = new();

	/// <summary>Gets the folder the file server serves.</summary>
	public string Root => _root.FullName;

	/// <summary>Gets the services of the server.</summary>
	public IServiceProvider Services => _server;

	public SshAuditTrail Trail => _server.GetRequiredService<SshAuditTrail>();

	public ISshServerConnections Connections => _server.GetRequiredService<ISshServerConnections>();

	public ISshServerAdministration Administration => _server.GetRequiredService<ISshServerAdministration>();

	public ISshRegistry Registry => _server.GetRequiredService<ISshRegistry>();

	public ISshSftpClientFactory Sftp => _client.GetRequiredService<ISshSftpClientFactory>();

	public static async Task<AuditHost> StartAsync(AuditSettings settings, CancellationToken cancellationToken)
	{
		AuditHost host = new(settings);
		host._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return host;
	}

	/// <summary>Connects as <see cref="USER"/>, by password unless methods are given.</summary>
	public ValueTask<ISshConnection> ConnectAsync(CancellationToken cancellationToken, params ISshClientAuthenticationMethod[] methods) =>
		_client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = USER,
				Credentials = new SshCredentialSet
				{
					Methods = methods.Length > 0 ? methods : [new SshPasswordAuthenticationMethod(new FixedPassword(PASSWORD))],
				},
			},
			cancellationToken);

	/// <summary>Connects as <see cref="USER"/> over a carrier the server is taken to have opened.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client takes the carrier over.")]
	public async Task<ISshConnection> ConnectCallHomeAsync(CancellationToken cancellationToken)
	{
		ISshCarrier carrier = await _listener.ConnectAsync(new DnsEndPoint("server.example", 22), cancellationToken);
		SshConnectionIdentity server = new()
		{
			HostName = "server.example",
			Port = 22,
			UserName = USER,
			HostTrust = new SshHostTrust
			{
				Verifier = new SshKnownHostVerifier(new TrustedHost(new SshKnownHost { HostName = "server.example", Port = 22, Kind = SshKnownHostKind.Trusted, Key = _hostKey.PublicKey })),
			},
			Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new FixedPassword(PASSWORD))] },
		};
		await using ISshServerHandshake handshake = await _client.GetRequiredService<ISshCarrierClient>()
			.HandshakeAsync(carrier, [server], cancellationToken);

		return await handshake.AuthenticateAsync(cancellationToken);
	}

	/// <summary>Asks for a command on a session channel.</summary>
	public static async Task<bool> ExecAsync(ISshChannel channel, string command, CancellationToken cancellationToken) =>
		await channel.SendRequestAsync(new SshRequest("exec", new PeerDataWriter().WriteString(command).ToArray(), WantReply: true), cancellationToken);

	/// <summary>Runs a command on a session channel of its own.</summary>
	public static async Task RunAsync(ISshConnection connection, string command, CancellationToken cancellationToken)
	{
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		Assert.True(await ExecAsync(channel, command, cancellationToken));
	}

	/// <summary>Sends data through a forwarding to an echo on the loopback address and reads it back.</summary>
	public static async Task EchoThroughForwardingAsync(ISshConnection connection, byte[] data, CancellationToken cancellationToken)
	{
		using TcpListener echo = new(IPAddress.Loopback, 0);
		echo.Start();
		Task serving = Task.Run(
			async () =>
			{
				using TcpClient accepted = await echo.AcceptTcpClientAsync(cancellationToken);
				NetworkStream stream = accepted.GetStream();
				byte[] received = new byte[data.Length];
				await stream.ReadExactlyAsync(received, cancellationToken);
				await stream.WriteAsync(received, cancellationToken);
			},
			cancellationToken);

		ReadOnlyMemory<byte> open = new PeerDataWriter()
			.WriteString("127.0.0.1")
			.WriteUInt32((uint)((IPEndPoint)echo.LocalEndpoint).Port)
			.WriteString("127.0.0.1")
			.WriteUInt32(40000)
			.ToArray();
		await using ISshChannel channel = await connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = open }, cancellationToken);
		await channel.Stream.WriteAsync(data, cancellationToken);
		byte[] echoed = new byte[data.Length];
		await channel.Stream.ReadExactlyAsync(echoed, cancellationToken);

		Assert.Equal(data, echoed);
		await serving;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _client.DisposeAsync();
		await _server.DisposeAsync();
		await _listener.DisposeAsync();
		_hostKey.Dispose();
		_root.Delete(recursive: true);
	}
}
