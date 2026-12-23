// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Carriers.ProxyProtocol.Doubles;

/// <summary>The server library on a listener that the test feeds, with its audit events kept.</summary>
internal sealed class RelayedServer : IAsyncDisposable
{
	public const string OWNER = "Contoso.Ssh.Tests";

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly Channel<ISshCarrier> _incoming = System.Threading.Channels.Channel.CreateUnbounded<ISshCarrier>();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private RelayedServer(Action<ISshServerBuilder>? configure)
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(OWNER, new NoPassword());
		builder.UseListener(OWNER, new FedListenerFactory(_incoming.Reader));
		builder.AddAddressPolicy(OWNER, "record", Addresses);
		services.AddSingleton<ILoggerFactory>(new OneLoggerFactory(Log));
		builder.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", Audit));
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public RecordingAuditSink Audit { get; } = new();

	/// <summary>Gets what the server asked about every address it went on with.</summary>
	public RecordingAddressPolicy Addresses { get; } = new();

	public RecordingLogger Log { get; } = new();

	public IReadOnlyList<SshServerConnectionInfo> Connections => _provider.GetRequiredService<ISshServerConnections>().List();

	public static RelayedServer Create(Action<ISshServerBuilder>? configure = null) => new(configure);

	/// <summary>Makes a server that reads the header of the relay at <paramref name="relay"/>.</summary>
	public static RelayedServer Behind(IPEndPoint relay, Action<ISshServerBuilder>? configure = null, TimeProvider? time = null)
	{
		SshProxyProtocolOptions options = new() { TimeProvider = time ?? TimeProvider.System };
		options.TrustedRelays.Add(new IPNetwork(relay.Address, 32));

		return new RelayedServer(builder =>
		{
			builder.ConfigureTransport(transport => transport.AddCarrierLayer(OWNER, SshProxyProtocolCarrierLayer.LAYER_NAME, new SshProxyProtocolCarrierLayer(options)));
			configure?.Invoke(builder);
		});
	}

	/// <summary>Validates the configuration and starts what the server registered, as a generic host does.</summary>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		_provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	/// <summary>Stops what was started, with no time left for connections to end by themselves.</summary>
	public async Task StopAtOnceAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}
	}

	/// <summary>Connects to the server from <paramref name="peer"/> and returns that end.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the caller the other.")]
	public InMemoryCarrier Connect(IPEndPoint peer)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(clientEndPoint: peer, serverEndPoint: new IPEndPoint(IPAddress.Parse("10.0.0.9"), 22));
		_incoming.Writer.TryWrite(server);

		return client;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(CancellationToken.None);
		}

		await _provider.DisposeAsync();
		_hostKey.Dispose();
	}

	private sealed class OneLoggerFactory(ILogger logger) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => logger;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public void Dispose()
		{
		}
	}

	private sealed class NoPassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class FedListenerFactory(ChannelReader<ISshCarrier> incoming) : ISshServerListenerFactory
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(new FedListener(incoming));
	}

	private sealed class FedListener(ChannelReader<ISshCarrier> incoming) : ISshServerListener
	{
		private readonly CancellationTokenSource _disposed = new();

		public EndPoint? LocalEndPoint => null;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token, cancellationToken);

			try
			{
				return await incoming.ReadAsync(either.Token);
			}
			catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(FedListener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _disposed.CancelAsync();
			_disposed.Dispose();
		}
	}
}

/// <summary>Keeps every address it is asked about, and objects to none.</summary>
internal sealed class RecordingAddressPolicy : ISshAddressPolicy
{
	public ConcurrentQueue<EndPoint?> Asked { get; } = new();

	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue(remoteEndPoint);

		return ValueTask.FromResult(SshAuthorizationDecision.Abstain);
	}
}

/// <summary>Keeps every audit event.</summary>
internal sealed class RecordingAuditSink : ISshAuditSink
{
	private readonly Channel<SshAuditEvent> _arrived = System.Threading.Channels.Channel.CreateUnbounded<SshAuditEvent>();

	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);
		_arrived.Writer.TryWrite(auditEvent);

		return ValueTask.CompletedTask;
	}

	/// <summary>Waits until an event names <paramref name="peer"/> as its remote address.</summary>
	public async Task<SshAuditEvent> WaitForAsync(IPEndPoint peer, CancellationToken cancellationToken)
	{
		while (true)
		{
			SshAuditEvent next = await _arrived.Reader.ReadAsync(cancellationToken);

			if (peer.Equals(next.RemoteEndPoint))
			{
				return next;
			}
		}
	}
}
