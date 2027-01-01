// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.X11.Doubles;

/// <summary>
/// The server library with X11 forwarding, listening on in-memory carriers, with a listener double in the place of the
/// display listener.
/// </summary>
internal sealed class X11Server : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ConcurrentQueue<InMemoryCarrier> _carriers = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private X11Server(bool permitted, bool loopback, ILoggerFactory? log, ISshAuditSink? audit, Action<ISshServerBuilder>? configure)
	{
		Connector = new InMemoryCarrierConnector { Configure = (client, _) => _carriers.Enqueue(client) };
		ServiceCollection services = new();

		if (log is not null)
		{
			services.AddSingleton(log);
		}

		ISshServerBuilder builder = services.AddSshServer();

		if (audit is not null)
		{
			builder.ConfigureGovernance(governance => governance.AddAuditSink(X11Client.OWNER, "test", audit));
		}

		builder.UseShellHandler(X11Client.OWNER, Shell);
		builder.AddAuthorizationPolicy(X11Client.OWNER, "test", new EveryRequest());
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		builder.AddHostKey(X11Client.OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(X11Client.OWNER, new SinglePassword());
		builder.UseListener(X11Client.OWNER, new CarrierListenerFactory(Connector));
		builder.ConfigureForwarding(scope =>
		{
			scope.AddX11Forwarding(X11Client.OWNER);

			if (!loopback)
			{
				scope.RemoveForwardingListenerFactory(X11Client.OWNER, SshX11ListenerFactory.PROTOCOL_NAME);
				scope.AddForwardingListenerFactory(X11Client.OWNER, Listeners);
			}

			if (permitted)
			{
				scope.AddForwardingPolicy(X11Client.OWNER, "test", new AllowPolicy());
			}
		});
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public InMemoryCarrierConnector Connector { get; }

	public DisplayListenerFactory Listeners { get; } = new();

	/// <summary>Gets what keeps the sessions whose shell was started.</summary>
	public ShellRecorder Shell { get; } = new();

	/// <summary>Makes a started server.</summary>
	/// <param name="permitted">Whether a policy allows forwarding; a server has none by default.</param>
	/// <param name="cancellationToken">Observed while the server starts.</param>
	/// <param name="loopback">Whether the server listens on a TCP port of its own, as it does by default.</param>
	/// <param name="log">What the server logs to.</param>
	/// <param name="audit">What takes the server's audit events.</param>
	/// <param name="configure">Further set-up.</param>
	public static async Task<X11Server> StartAsync(
		bool permitted,
		CancellationToken cancellationToken,
		bool loopback = false,
		ILoggerFactory? log = null,
		ISshAuditSink? audit = null,
		Action<ISshServerBuilder>? configure = null)
	{
		X11Server server = new(permitted, loopback, log, audit, configure);
		server._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in server._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return server;
	}

	/// <summary>Breaks every carrier, as a lost network does.</summary>
	public void Drop()
	{
		foreach (InMemoryCarrier carrier in _carriers)
		{
			carrier.Abort();
		}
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

	private sealed class AllowPolicy : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}

	private sealed class EveryRequest : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class SinglePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PeerSshServer.PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class CarrierListenerFactory(InMemoryCarrierConnector connector) : ISshServerListenerFactory
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(new CarrierListener(connector));
	}

	private sealed class CarrierListener(InMemoryCarrierConnector connector) : ISshServerListener
	{
		private readonly CancellationTokenSource _disposed = new();

		public EndPoint? LocalEndPoint => null;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token, cancellationToken);

			try
			{
				return await connector.AcceptAsync(either.Token);
			}
			catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(CarrierListener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _disposed.CancelAsync();
			_disposed.Dispose();
		}
	}
}
