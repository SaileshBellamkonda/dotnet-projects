// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.HostKeys.Rotation.Doubles;

/// <summary>Names and waits shared by the ends of a test connection.</summary>
internal static class RotationHost
{
	public const string OWNER = "tests";
	public const string HOST = "server.example";
	public const string USER = "tester";
	public const string PASSWORD = "correct-horse";

	/// <summary>How long a test waits for something that must not happen.</summary>
	public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(500);

	public static SshKnownHost Known(TestKey key) => new()
	{
		HostName = HOST,
		Port = 22,
		Key = key.Key.PublicKey,
		Kind = SshKnownHostKind.Trusted,
	};

	/// <summary>Lets the other side process what was sent, then gives background work a moment.</summary>
	public static async Task SettleAsync(ISshConnection connection, CancellationToken cancellationToken)
	{
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("ping@example.com", default, WantReply: true), cancellationToken).ConfigureAwait(false);
		Assert.False(reply.Succeeded);
		await Task.Delay(Settle, cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>A client of the client library with a known-hosts store.</summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container owns what is registered.")]
internal sealed class RotationClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public RotationClient(
		InMemoryCarrierConnector connector,
		RotationStore store,
		bool rotation = true,
		Action<SshHostKeyRotationOptions>? options = null,
		ILogger? log = null,
		Action<ISshClientBuilder>? also = null,
		Action<IServiceCollection>? before = null)
	{
		ServiceCollection services = new();
		before?.Invoke(services);

		if (log is not null)
		{
			services.AddSingleton<ILoggerFactory>(new SingleLoggerFactory(log));
			services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(RotationHost.OWNER, connector));
		builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(RotationHost.OWNER, store));

		if (rotation)
		{
			builder.AddHostKeyRotation(RotationHost.OWNER, options);
		}

		also?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets the hooks the client has, to ask one about a connection that is only described.</summary>
	public IEnumerable<ISshClientConnectionHook> Hooks => _provider.GetServices<ISshClientConnectionHook>();

	public Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken) => _provider.GetRequiredService<ISshClient>().ConnectAsync(
		new SshConnectionIdentity
		{
			HostName = RotationHost.HOST,
			Port = 22,
			UserName = RotationHost.USER,
			Credentials = new SshCredentialSet { Methods = [new PasswordMethod(RotationHost.PASSWORD)] },
		},
		cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _provider.DisposeAsync();
}

/// <summary>A server of the server library with the given host keys.</summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container owns what is registered.")]
internal sealed class RotationServer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	private RotationServer(ServiceProvider provider) => _provider = provider;

	public static async Task<RotationServer> StartAsync(
		InMemoryCarrierConnector connector,
		IReadOnlyList<ISshSigner> hostKeys,
		CancellationToken cancellationToken,
		bool rotation = true,
		Action<SshHostKeyRotationOptions>? options = null,
		Action<ISshServerBuilder>? also = null,
		Action<IServiceCollection>? before = null)
	{
		ServiceCollection services = new();
		before?.Invoke(services);
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(RotationHost.OWNER, new ConnectorListener(connector));
		builder.UsePasswordVerifier(RotationHost.OWNER, new OnePassword());
		builder.AddAuthorizationPolicy(RotationHost.OWNER, "test", new AllowEverything());
		builder.ConfigureAlgorithms(algorithms => algorithms.AddLegacyAlgorithms(RotationHost.OWNER));

		for (int i = 0; i < hostKeys.Count; i++)
		{
			builder.AddHostKey(RotationHost.OWNER, $"key{i}", hostKeys[i]);
		}

		if (rotation)
		{
			builder.AddHostKeyRotation(RotationHost.OWNER, options);
		}

		also?.Invoke(builder);
		ServiceProvider provider = services.BuildServiceProvider();
		provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return new RotationServer(provider);
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(RotationHost.PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class AllowEverything : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}

/// <summary>
/// A server made from the protocol library, which advertises and proves only what the test sends, so that a client can be
/// shown anything.
/// </summary>
internal sealed class RawServer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly TestKey _hostKey;
	private readonly Channel<SshRequest> _requests = Channel.CreateUnbounded<SshRequest>();
	private readonly List<IAsyncDisposable> _opened = [];

	public RawServer(TestKey hostKey)
	{
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
		_hostKey = hostKey;
	}

	/// <summary>Gets the global requests the client sent, in the order they arrived.</summary>
	public ChannelReader<SshRequest> Requests => _requests.Reader;

	/// <summary>Gets or sets how a proof request is answered; a failure at first.</summary>
	public Func<SshRequest, ValueTask<SshRequestReply>> Prove { get; set; } = _ => ValueTask.FromResult(new SshRequestReply(false, default));

	/// <summary>Takes a client through authentication and starts the connection.</summary>
	public async Task<SshConnection> AcceptAsync(InMemoryCarrierConnector connector, CancellationToken cancellationToken)
	{
		SshTransport transport = await AcceptRequestAsync(connector, cancellationToken).ConfigureAwait(false);
		await transport.SendAsync(SshAuthenticationMessages.Success(), cancellationToken).ConfigureAwait(false);
		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions
		{
			UserName = RotationHost.USER,
			GlobalRequestHandlers =
			[
				new RecordedRequests(RotationWire.PROOF, _requests.Writer, request => Prove(request)),
				new RecordedRequests(RotationWire.VENDOR_PROOF, _requests.Writer, request => Prove(request)),
			],
		});
		_opened.Add(connection);

		return connection;
	}

	/// <summary>Takes a client up to its password request, which is left unanswered.</summary>
	public async Task<SshTransport> AcceptRequestAsync(InMemoryCarrierConnector connector, CancellationToken cancellationToken)
	{
		SshServerTransportOptions options = new() { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey.Key] };
		InMemoryCarrier carrier = await connector.AcceptAsync(cancellationToken).ConfigureAwait(false);
		SshTransport transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		_opened.Add(transport);
		await transport.AcceptServiceAsync(cancellationToken).ConfigureAwait(false);
		SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));

		// A client asks which methods there are before it spends its password.
		if (request.MethodName == "none")
		{
			await transport.SendAsync(SshAuthenticationMessages.Failure(["password"], partialSuccess: false), cancellationToken).ConfigureAwait(false);
			request = SshAuthenticationMessages.ParseRequest(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
		}

		Assert.Equal("password", request.MethodName);

		return transport;
	}

	/// <summary>Sends an advertisement of the blobs.</summary>
	public static Task AdvertiseAsync(SshConnection connection, CancellationToken cancellationToken, params IEnumerable<byte[]> blobs) =>
		AdvertiseAsync(connection, RotationWire.ADVERTISEMENT, cancellationToken, blobs);

	public static async Task AdvertiseAsync(SshConnection connection, string name, CancellationToken cancellationToken, params IEnumerable<byte[]> blobs) =>
		await connection.SendGlobalRequestAsync(new SshRequest(name, RotationWire.Strings(blobs), WantReply: false), cancellationToken).ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		for (int i = _opened.Count - 1; i >= 0; i--)
		{
			await _opened[i].DisposeAsync().ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}

/// <summary>A client made from the protocol library, which asks a server for proofs as the test says.</summary>
internal sealed class RawClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshTransport _transport;

	private RawClient(ServiceProvider provider, SshTransport transport, SshConnection connection, ChannelReader<SshRequest> advertisements)
	{
		_provider = provider;
		_transport = transport;
		Connection = connection;
		Advertisements = advertisements;
	}

	public SshConnection Connection { get; }

	public ChannelReader<SshRequest> Advertisements { get; }

	public static async Task<RawClient> ConnectAsync(
		InMemoryCarrierConnector connector,
		CancellationToken cancellationToken,
		bool announce = true,
		Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		if (algorithms is not null)
		{
			builder.ConfigureAlgorithms(algorithms);
		}

		ServiceProvider provider = services.BuildServiceProvider();
		SshClientTransportOptions options = new()
		{
			Registry = provider.GetRequiredService<ISshRegistry>(),
			HostName = RotationHost.HOST,
			HostKeyVerifier = new TrustingVerifier(),
			Extensions = announce ? [new HostKeysAnnouncement()] : [],
		};
		ISshCarrier carrier = await connector.ConnectAsync(new System.Net.DnsEndPoint(RotationHost.HOST, 22), cancellationToken).ConfigureAwait(false);
		SshTransport transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		await transport.RequestServiceAsync("ssh-userauth", cancellationToken).ConfigureAwait(false);
		SshAuthenticationRequest request = new()
		{
			UserName = RotationHost.USER,
			ServiceName = "ssh-connection",
			MethodName = "password",
			MethodFields = new PeerDataWriter().WriteBoolean(false).WriteString(RotationHost.PASSWORD).ToArray(),
		};
		await transport.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken).ConfigureAwait(false);
		SshAuthenticationMessages.ParseSuccess(await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));

		Channel<SshRequest> seen = Channel.CreateUnbounded<SshRequest>();
		Func<SshRequest, ValueTask<SshRequestReply>> ignore = _ => ValueTask.FromResult(new SshRequestReply(false, default));
		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions
		{
			UserName = RotationHost.USER,
			GlobalRequestHandlers =
			[
				new RecordedRequests(RotationWire.ADVERTISEMENT, seen.Writer, ignore),
				new RecordedRequests(RotationWire.VENDOR_ADVERTISEMENT, seen.Writer, ignore),
			],
		});

		return new RawClient(provider, transport, connection, seen.Reader);
	}

	/// <summary>Asks for proof of the blobs.</summary>
	public Task<SshRequestReply> ProveAsync(CancellationToken cancellationToken, params IEnumerable<byte[]> blobs) =>
		Connection.SendGlobalRequestAsync(new SshRequest(RotationWire.PROOF, RotationWire.Strings(blobs), WantReply: true), cancellationToken).AsTask();

	public async ValueTask DisposeAsync()
	{
		await Connection.DisposeAsync().ConfigureAwait(false);
		await _transport.DisposeAsync().ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}
