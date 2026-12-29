// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Extensions.Experimental.Doubles;

/// <summary>Names the ends of a test connection share.</summary>
internal static class Ends
{
	public const string OWNER = "tests";
	public const string USER = "alice";
	public const string PASSWORD = "correct-horse";
	public const string HOST = "server.example";
}

/// <summary>A server of the server library on a <see cref="QueueListener"/> that takes one password.</summary>
internal sealed class LibraryServer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	private LibraryServer(ServiceProvider provider) => _provider = provider;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container owns what is registered.")]
	public static ServiceProvider Build(QueueListener listener, IReadOnlyList<ISshSigner> hostKeys, Action<ISshServerBuilder>? configure)
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(Ends.OWNER, listener);

		for (int i = 0; i < hostKeys.Count; i++)
		{
			builder.AddHostKey(Ends.OWNER, $"key{i}", hostKeys[i]);
		}

		builder.UsePasswordVerifier(Ends.OWNER, new OnePassword());
		builder.AddAuthorizationPolicy(Ends.OWNER, "test", new AllowEverything());
		configure?.Invoke(builder);

		return services.BuildServiceProvider();
	}

	public static async Task<LibraryServer> StartAsync(
		QueueListener listener,
		IReadOnlyList<ISshSigner> hostKeys,
		Action<ISshServerBuilder>? configure,
		CancellationToken cancellationToken)
	{
		ServiceProvider provider = Build(listener, hostKeys, configure);
		provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return new LibraryServer(provider);
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	internal sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(Ends.PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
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

/// <summary>A client of the client library on a <see cref="QueueConnector"/>.</summary>
internal sealed class LibraryClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public LibraryClient(QueueConnector connector, Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(Ends.OWNER, connector));
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken, SshHostTrust? trust = null) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(Identity(trust), cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	/// <summary>Gets who connects to the test host, with the password of the test server.</summary>
	public static SshConnectionIdentity Identity(SshHostTrust? trust = null) => new()
	{
		HostName = Ends.HOST,
		Port = 22,
		UserName = Ends.USER,
		HostTrust = trust ?? new SshHostTrust { Verifier = new TrustingVerifier() },
		Credentials = new SshCredentialSet { Methods = [new Password()] },
	};

	private sealed class Password : ISshClientAuthenticationMethod
	{
		public string Name => "password";

		public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
		{
			await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(Ends.PASSWORD).ToArray(), cancellationToken).ConfigureAwait(false);
			await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}

/// <summary>
/// One application with a client and a server of one name in one container, as a gateway or a jump host has them: the
/// server takes connections on one listener and the client opens them on another.
/// </summary>
internal sealed class Gateway : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	private Gateway(ServiceProvider provider) => _provider = provider;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container owns what is registered.")]
	public static async Task<Gateway> StartAsync(
		bool clientFirst,
		QueueListener inbound,
		QueueListener outbound,
		ISshSigner hostKey,
		Action<ISshClientBuilder>? client,
		Action<ISshServerBuilder>? server,
		CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() =>
			{
				ISshClientBuilder builder = services.AddSshClient();
				builder.ConfigureTransport(transport => transport.UseCarrierConnector(Ends.OWNER, new QueueConnector(outbound)));
				client?.Invoke(builder);
			},
			() =>
			{
				ISshServerBuilder builder = services.AddSshServer();
				builder.UseListener(Ends.OWNER, inbound);
				builder.AddHostKey(Ends.OWNER, "key", hostKey);
				builder.UsePasswordVerifier(Ends.OWNER, new LibraryServer.OnePassword());
				builder.AddAuthorizationPolicy(Ends.OWNER, "test", new LibraryServer.AllowEverything());
				server?.Invoke(builder);
			},
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		ServiceProvider provider = services.BuildServiceProvider();
		provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return new Gateway(provider);
	}

	/// <summary>Connects out with the application's own client.</summary>
	public Task<ISshConnection> ConnectOutAsync(CancellationToken cancellationToken) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(LibraryClient.Identity(), cancellationToken).AsTask();

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
	}
}
