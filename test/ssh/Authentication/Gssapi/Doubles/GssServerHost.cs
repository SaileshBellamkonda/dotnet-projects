// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>The server library on in-memory carriers, and raw clients that reach it at the transport.</summary>
internal sealed class GssServerHost : IAsyncDisposable
{
	public const string OWNER = "Contoso.Ssh.Tests";

	private static readonly EndPoint Target = new DnsEndPoint("server.example.com", 22);

	private readonly ServiceProvider _provider;
	private readonly ServiceProvider _clientProvider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly List<IAsyncDisposable> _clients = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private GssServerHost(Action<ISshServerBuilder> configure, bool withHostKey)
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		if (withHostKey)
		{
			builder.AddHostKey(OWNER, "test", _hostKey);
		}

		builder.UseListener(OWNER, new CarrierListenerFactory(Connector));
		builder.AddAuthorizationPolicy(OWNER, "login", new LoginOnly());
		configure(builder);
		_provider = services.BuildServiceProvider();
		ServiceCollection client = new();
		client.AddSsh();
		_clientProvider = client.BuildServiceProvider();
	}

	public InMemoryCarrierConnector Connector { get; } = new();

	/// <summary>Makes a started server with the methods <paramref name="configure"/> adds.</summary>
	public static Task<GssServerHost> StartAsync(Action<ISshServerBuilder> configure, CancellationToken cancellationToken) =>
		StartAsync(new GssServerHost(configure, withHostKey: true), cancellationToken);

	/// <summary>As <see cref="StartAsync(Action{ISshServerBuilder}, CancellationToken)"/>, with no host key registered.</summary>
	public static Task<GssServerHost> StartWithoutHostKeyAsync(Action<ISshServerBuilder> configure, CancellationToken cancellationToken) =>
		StartAsync(new GssServerHost(configure, withHostKey: false), cancellationToken);

	private static async Task<GssServerHost> StartAsync(GssServerHost host, CancellationToken cancellationToken)
	{
		host._provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}

		return host;
	}

	/// <summary>Connects a transport and requests the authentication service.</summary>
	public async Task<SshTransport> ConnectAsync(CancellationToken cancellationToken, Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		ISshRegistry registry = _clientProvider.GetRequiredService<ISshRegistry>();

		if (algorithms is not null)
		{
			ServiceCollection services = new();
			services.AddSsh().ConfigureAlgorithms(algorithms);
			ServiceProvider provider = services.BuildServiceProvider();
			_clients.Add(provider);
			registry = provider.GetRequiredService<ISshRegistry>();
		}

		SshClientTransportOptions options = new()
		{
			Registry = registry,
			HostName = "server.example.com",
			HostKeyVerifier = new TrustingVerifier(),
		};
		SshTransport transport = await SshTransport.ConnectAsync(await Connector.ConnectAsync(Target, cancellationToken), options, cancellationToken);
		_clients.Add(transport);
		await transport.RequestServiceAsync("ssh-userauth", cancellationToken);

		return transport;
	}

	/// <summary>Logs <c>alice</c> in with the client library.</summary>
	public async Task<ISshConnection> LogInAsync(CancellationToken cancellationToken, params ISshClientAuthenticationMethod[] methods)
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, Connector));
		ServiceProvider provider = services.BuildServiceProvider();
		_clients.Add(provider);
		ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.com",
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = methods },
			},
			cancellationToken);
		_clients.Add(connection);

		return connection;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable client in Enumerable.Reverse(_clients))
		{
			await client.DisposeAsync();
		}

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _provider.DisposeAsync();
		await _clientProvider.DisposeAsync();
		_hostKey.Dispose();
	}

	internal sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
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
