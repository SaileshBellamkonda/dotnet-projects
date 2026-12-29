// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.TestKit.InMemory;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Algorithms.Experimental.Doubles;

/// <summary>Registrations and transports of the tests.</summary>
internal static class Ends
{
	public const string OWNER = "tests";
	public const string USER = "alice";

	public static ServiceProvider Provider(Action<ISshBuilder>? configure = null, Action<IServiceCollection>? register = null)
	{
		ServiceCollection services = new();
		register?.Invoke(services);
		ISshBuilder builder = services.AddSsh();
		configure?.Invoke(builder);

		return services.BuildServiceProvider();
	}

	public static ServiceProvider With(Action<ISshAlgorithmsBuilder> algorithms) => Provider(builder => builder.ConfigureAlgorithms(algorithms));

	public static ISshRegistry Registry(ServiceProvider provider) => provider.GetRequiredService<ISshRegistry>();

	/// <summary>Runs the key exchange between two registrations.</summary>
	public static async Task<(SshTransport Client, SshTransport Server)> ConnectAsync(
		ISshRegistry client,
		ISshRegistry server,
		ISshSigner hostKey,
		CancellationToken cancellationToken,
		Func<ISshCarrier, ISshCarrier>? clientTap = null,
		Func<ISshCarrier, ISshCarrier>? serverTap = null)
	{
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		SshServerTransportOptions accepting = new() { Registry = server, HostKeys = [hostKey] };
		Task<SshTransport> accepted = SshTransport.AcceptAsync(serverTap?.Invoke(far) ?? far, accepting, cancellationToken).AsTask();
		SshClientTransportOptions connecting = new() { Registry = client, HostName = Wire.HOST, HostKeyVerifier = new TrustingVerifier() };
		SshTransport connected = await SshTransport.ConnectAsync(clientTap?.Invoke(near) ?? near, connecting, cancellationToken).ConfigureAwait(false);

		return (connected, await accepted.ConfigureAwait(false));
	}
}

/// <summary>A server of the server library with one host key that accepts one user key.</summary>
internal sealed class LibraryServer : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	private LibraryServer(ServiceProvider provider) => _provider = provider;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container owns what is registered.")]
	public static async Task<LibraryServer> StartAsync(
		InMemoryCarrierConnector connector,
		ISshSigner hostKey,
		Action<ISshServerBuilder> configure,
		CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(Ends.OWNER, new ConnectorListener(connector));
		builder.AddHostKey(Ends.OWNER, "test", hostKey);
		builder.AddAuthorizationPolicy(Ends.OWNER, "test", new AllowEverything());
		configure(builder);
		ServiceProvider provider = services.BuildServiceProvider();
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

	private sealed class AllowEverything : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}

/// <summary>A client of the client library.</summary>
internal sealed class LibraryClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public LibraryClient(InMemoryCarrierConnector connector, Action<ISshClientBuilder> configure)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(Ends.OWNER, connector));
		configure(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Connects to the test host, trusting whatever key it has.</summary>
	public Task<ISshConnection> ConnectAsync(IReadOnlyList<ISshClientAuthenticationMethod> methods, CancellationToken cancellationToken) =>
		ConnectAsync(Wire.HOST, new SshHostTrust { Verifier = new TrustingVerifier() }, methods, cancellationToken);

	/// <summary>Connects to a host whose key is judged by what the client has configured.</summary>
	public Task<ISshConnection> ConnectByConfigurationAsync(string host, IReadOnlyList<ISshClientAuthenticationMethod> methods, CancellationToken cancellationToken) =>
		ConnectAsync(host, null, methods, cancellationToken);

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	private Task<ISshConnection> ConnectAsync(
		string host,
		SshHostTrust? trust,
		IReadOnlyList<ISshClientAuthenticationMethod> methods,
		CancellationToken cancellationToken) => _provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = host,
				Port = 22,
				UserName = Ends.USER,
				HostTrust = trust,
				Credentials = new SshCredentialSet { Methods = methods },
			},
			cancellationToken).AsTask();
}
