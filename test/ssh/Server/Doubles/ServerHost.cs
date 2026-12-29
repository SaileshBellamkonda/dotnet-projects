// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Authority;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// The server library in a container of its own, listening on a <see cref="QueueListener"/>, with one ECDSA host key
/// and, unless left out, <see cref="TestCommands"/> for commands. Unless it is made bare it has a password verifier that takes
/// <see cref="PASSWORD"/> from any user and a policy that allows everything.
/// </summary>
internal sealed class ServerHost : IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string PASSWORD = "correct-horse";

	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey? _hostKey;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public ServerHost(
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null,
		ILoggerFactory? log = null,
		bool withHostKey = true,
		bool withDefaults = true,
		bool withCommands = true)
	{
		ServiceCollection services = new();

		if (timeProvider is not null)
		{
			services.AddSingleton(timeProvider);
		}

		if (log is not null)
		{
			services.AddSingleton(log);
			services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(OWNER, Listener);

		if (withCommands)
		{
			builder.UseCommandHandler(OWNER, Commands);
		}

		if (withDefaults)
		{
			builder.UsePasswordVerifier(OWNER, new AnyUserPassword());
			builder.AddAuthorizationPolicy(OWNER, "test", new AllowEverything());
		}

		if (withHostKey)
		{
			_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
			builder.AddHostKey(OWNER, "test", _hostKey);
		}

		ServerAuthorities.Add(services, ServerAuthorities.UnderTest);
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public QueueListener Listener { get; } = new();

	public TestCommands Commands { get; } = new();

	public SshPublicKey HostKey => _hostKey?.PublicKey ?? throw new InvalidOperationException("The host has no key.");

	public ISshServerConnections Connections => _provider.GetRequiredService<ISshServerConnections>();

	public ISshCarrierServer CarrierServer => _provider.GetRequiredService<ISshCarrierServer>();

	public ISshCarrierRelay CarrierRelay => _provider.GetRequiredService<ISshCarrierRelay>();

	/// <summary>Makes a host and starts it.</summary>
	public static async Task<ServerHost> StartAsync(
		CancellationToken cancellationToken,
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null,
		ILoggerFactory? log = null)
	{
		ServerHost host = new(configure, timeProvider, log);
		await host.StartServicesAsync(cancellationToken);

		return host;
	}

	/// <summary>Makes a host without the password verifier and the policy, and starts it.</summary>
	public static async Task<ServerHost> StartBareAsync(
		CancellationToken cancellationToken,
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null,
		ILoggerFactory? log = null)
	{
		ServerHost host = new(configure, timeProvider, log, withDefaults: false);
		await host.StartServicesAsync(cancellationToken);

		return host;
	}

	/// <summary>Validates the configuration and starts what the server registered, as a generic host does.</summary>
	public async Task StartServicesAsync(CancellationToken cancellationToken)
	{
		_provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	/// <summary>Stops the server, which drains until <paramref name="drain"/> is cancelled.</summary>
	public async Task StopServicesAsync(CancellationToken drain)
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(drain);
		}
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			await StopServicesAsync(new CancellationToken(canceled: true));
		}
		finally
		{
			await _provider.DisposeAsync();
			_hostKey?.Dispose();
		}
	}

	internal sealed class AnyUserPassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	internal sealed class AllowEverything : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}
