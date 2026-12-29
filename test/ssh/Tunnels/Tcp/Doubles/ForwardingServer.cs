// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>The server library with TCP forwarding, listening on in-memory carriers.</summary>
internal sealed class ForwardingServer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ConcurrentQueue<InMemoryCarrier> _carriers = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private ForwardingServer(
		Action<ISshForwardingBuilder>? forwarding,
		Action<SshTcpForwardingOptions>? tcp,
		Action<ISshServerBuilder>? configure,
		TimeProvider? timeProvider,
		Action<IServiceCollection>? before)
	{
		Connector = new InMemoryCarrierConnector { Configure = (client, _) => _carriers.Enqueue(client) };
		ServiceCollection services = new();
		before?.Invoke(services);

		if (timeProvider is not null)
		{
			services.AddSingleton(timeProvider);
		}

		ISshServerBuilder builder = services.AddSshServer();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		builder.AddHostKey(ForwardingClient.OWNER, "test", _hostKey);
		builder.UsePasswordVerifier(ForwardingClient.OWNER, new SinglePassword());
		builder.UseListener(ForwardingClient.OWNER, new CarrierListenerFactory(Connector));
		builder.AddAuthorizationPolicy(ForwardingClient.OWNER, "login", new LoginOnly());
		builder.ConfigureForwarding(scope =>
		{
			scope.AddTcpForwarding(ForwardingClient.OWNER, tcp);
			forwarding?.Invoke(scope);
		});
		configure?.Invoke(builder);
		RemoteExclusions.SkipTheRunningTest();
		SeparatedTestServers.SeparateWhenAsked(services);
		_provider = services.BuildServiceProvider();
	}

	public InMemoryCarrierConnector Connector { get; }

	public static ForwardingServer Create(
		Action<ISshForwardingBuilder>? forwarding = null,
		Action<SshTcpForwardingOptions>? tcp = null,
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null,
		Action<IServiceCollection>? before = null) => new(forwarding, tcp, configure, timeProvider, before);

	/// <summary>Adds a policy that allows what <paramref name="rule"/> accepts.</summary>
	public static Action<ISshForwardingBuilder> Allow(Func<SshForwardingContext, bool> rule) =>
		scope => scope.AddForwardingPolicy(ForwardingClient.OWNER, "test", new RulePolicy(rule));

	public static Action<ISshForwardingBuilder> AllowAll() => Allow(static _ => true);

	/// <summary>Puts a connector in the place of the TCP one, after the policy that allows everything.</summary>
	public static Action<ISshForwardingBuilder> With(ISshForwardingConnector connector, bool allow = true) => scope =>
	{
		scope.RemoveForwardingConnector(ForwardingClient.OWNER, SshTcpForwardingProtocol.PROTOCOL_NAME);
		scope.AddForwardingConnector(ForwardingClient.OWNER, connector);

		if (allow)
		{
			AllowAll()(scope);
		}
	};

	/// <summary>Puts a listener factory in the place of the TCP one.</summary>
	public static Action<ISshForwardingBuilder> With(ISshForwardingListenerFactory listener, bool allow = true) => scope =>
	{
		scope.RemoveForwardingListenerFactory(ForwardingClient.OWNER, SshTcpForwardingProtocol.PROTOCOL_NAME);
		scope.AddForwardingListenerFactory(ForwardingClient.OWNER, listener);

		if (allow)
		{
			AllowAll()(scope);
		}
	};

	/// <summary>Validates the configuration and starts what the server registered, as a generic host does.</summary>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		_provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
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

	private sealed class SinglePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(ForwardingClient.PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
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

/// <summary>Lets every user log in and grants nothing else.</summary>
internal sealed class LoginOnly : ISshAuthorizationPolicy
{
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(request.Kind == SshAuthorizationKind.Login ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
}
