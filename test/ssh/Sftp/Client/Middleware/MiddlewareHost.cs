// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Client.Middleware;
using GoldBull.Ssh.Sftp.Extensions;
using GoldBull.Ssh.Sftp.Models;
using GoldBull.Ssh.Sftp.Server;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Sftp.Client.Tests.Middleware;

// A client of the library against a server of the library, whose path policy notes everything a packet asked it.
internal sealed class MiddlewareHost : IAsyncDisposable
{
	private const string OWNER = "tests";
	private const string PASSWORD = "correct-horse";

	private readonly DirectoryInfo _base = Directory.CreateTempSubdirectory("sftp-middleware-");
	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly InMemoryCarrierConnector _network = new();
	private readonly ConcurrentQueue<string> _asked = new();
	private readonly ConcurrentQueue<SshAuditEvent> _events = new();
	private ServiceProvider _server = null!;
	private ServiceProvider _client = null!;
	private ISshConnection _connection = null!;

	private MiddlewareHost()
	{
		Root = _base.CreateSubdirectory("remote").FullName;
		Local = _base.CreateSubdirectory("local").FullName;
	}

	/// <summary>Gets the folder the server serves.</summary>
	public string Root { get; }

	/// <summary>Gets a folder of the client.</summary>
	public string Local { get; }

	/// <summary>Gets what the server was asked about its paths.</summary>
	public IReadOnlyList<string> Asked => [.. _asked];

	/// <summary>Gets the audit events of the client.</summary>
	public IReadOnlyList<SshAuditEvent> Events => [.. _events];

	public ISshSftpClient Sftp { get; private set; } = null!;

	public string Remote(string name) => System.IO.Path.Combine(Root, name);

	public static async Task<MiddlewareHost> StartAsync(
		Action<ISshClientBuilder> configure,
		Action<SshSftpClientOptions>? options,
		CancellationToken cancellationToken)
	{
		MiddlewareHost host = new();
		host.StartServer();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		host.StartClient(configure, options);
		host._connection = await host._client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example",
				Port = 22,
				UserName = "tester",
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new OnePassword())] },
			},
			cancellationToken);
		host.Sftp = await host._client.GetRequiredService<ISshSftpClientFactory>().OpenAsync(host._connection, cancellationToken);

		return host;
	}

	public async ValueTask DisposeAsync()
	{
		await Sftp.DisposeAsync();
		await _connection.DisposeAsync();

		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _client.DisposeAsync();
		await _server.DisposeAsync();
		_hostKey.Dispose();
		_base.Delete(recursive: true);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes what it is given.")]
	private void StartServer()
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(OWNER, new Listener(_network));
		builder.UsePasswordVerifier(OWNER, new AnyPassword());
		builder.AddAuthorizationPolicy(OWNER, "test", new AllowAll());
		builder.AddPathPolicy(OWNER, "test", new Noting(_asked));
		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.ConfigureChannels(channels =>
		{
			channels.AddSftpServer(OWNER, static options => options.Enabled = true);
			channels.UseSftpLocalFileSystem(OWNER, Root);
			channels.AddSftpExtension(OWNER, new Echo());
		});
		_server = services.BuildServiceProvider();
		_server.GetService<IStartupValidator>()?.Validate();
	}

	private void StartClient(Action<ISshClientBuilder> configure, Action<SshSftpClientOptions>? options)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, _network));
		builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(OWNER, new OneHost(_hostKey.PublicKey)));
		builder.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", new Sink(_events)));
		builder.ConfigureChannels(channels => channels.AddSftpClient(OWNER, sftp =>
		{
			sftp.Enabled = true;
			options?.Invoke(sftp);
		}));
		configure(builder);
		_client = services.BuildServiceProvider();
		_client.GetService<IStartupValidator>()?.Validate();
	}

	// An extension of an application, which the client asks the middleware about like any other request.
	private sealed class Echo : ISshSftpExtensionHandler
	{
		public SshSftpExtension Announcement => new("own@tests.invalid", "1"u8.ToArray());

		public IReadOnlyList<byte> PacketTypes { get; } = [];

		public ValueTask<SshSftpExtensionReply> HandleAsync(ISshSftpExtensionRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshSftpExtensionReply { Data = request.Data.ToArray() });
	}

	private sealed class Listener(InMemoryCarrierConnector network) : ISshServerListenerFactory, ISshServerListener
	{
		public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default) => await network.AcceptAsync(cancellationToken);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class AnyPassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Accepted });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			VerifyAsync(attempt, cancellationToken);
	}

	private sealed class AllowAll : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class Noting(ConcurrentQueue<string> asked) : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default)
		{
			asked.Enqueue($"{request.Operation} {request.Path}");

			return ValueTask.FromResult(SshAuthorizationDecision.Allow);
		}
	}

	private sealed class Sink(ConcurrentQueue<SshAuditEvent> events) : ISshAuditSink
	{
		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}
	}

	private sealed class OnePassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(PASSWORD.ToCharArray());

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

/// <summary>A middleware of the client that notes what it is asked and can refuse it.</summary>
internal sealed class SftpGate : ISshClientMiddleware<SshSftpClientMiddlewareContext>
{
	private readonly ConcurrentQueue<SshSftpClientMiddlewareContext> _calls = new();

	public IReadOnlyList<SshSftpClientMiddlewareContext> Calls => [.. _calls];

	public Func<SshSftpClientMiddlewareContext, bool> Refuses { get; set; } = static _ => false;

	public Action<SshSftpClientMiddlewareContext>? Sees { get; set; }

	public void Clear() => _calls.Clear();

	public ValueTask InvokeAsync(SshSftpClientMiddlewareContext context, SshMiddlewareNext<SshSftpClientMiddlewareContext> next, CancellationToken cancellationToken = default)
	{
		_calls.Enqueue(context);
		Sees?.Invoke(context);

		return Refuses(context) ? ValueTask.CompletedTask : next(context, cancellationToken);
	}
}
