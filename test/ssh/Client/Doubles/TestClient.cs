// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A client as a consumer would set one up in a container, on a carrier connector of the test.</summary>
internal sealed class TestClient : IAsyncDisposable
{
	public const string OWNER = "Contoso.Ssh.Tests";

	private readonly ServiceProvider _provider;

	public TestClient(ISshCarrierConnector connector, Action<ISshClientBuilder>? configure = null, Action<IServiceCollection>? register = null)
	{
		ServiceCollection services = new();
		register?.Invoke(services);
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
		Client = _provider.GetRequiredService<ISshClient>();
	}

	public ISshClient Client { get; }

	public ISshConnectionPool Pool => _provider.GetRequiredService<ISshConnectionPool>();

	/// <summary>Gets a service of the container; the container disposes what was made last first.</summary>
	public T Resolve<T>()
		where T : notnull => _provider.GetRequiredService<T>();

	/// <summary>Makes a client whose known-hosts store holds the entries.</summary>
	public static TestClient Knowing(ISshCarrierConnector connector, params SshKnownHost[] entries) =>
		new(connector, builder => builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(OWNER, new MemoryKnownHostStore(entries))));

	public static SshConnectionIdentity Identity(
		string hostName = TestServer.HOST,
		int port = 22,
		SshHostTrust? trust = null,
		ISshClientAuthenticationMethod? method = null) => new()
		{
			HostName = hostName,
			Port = port,
			UserName = TestServer.USER,
			HostTrust = trust,
			Credentials = new SshCredentialSet { Methods = [method ?? new PasswordMethod(TestServer.PASSWORD)] },
		};

	/// <summary>Makes an identity that trusts the server and authenticates with the methods, in their order.</summary>
	public static SshConnectionIdentity Identity(TestServer server, params ISshClientAuthenticationMethod[] methods) => new()
	{
		HostName = TestServer.HOST,
		Port = 22,
		UserName = TestServer.USER,
		HostTrust = new SshHostTrust { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore(server.Entry())) },
		Credentials = new SshCredentialSet { Methods = methods },
	};

	public Task<ISshConnection> ConnectAsync(SshConnectionIdentity identity, CancellationToken cancellationToken) =>
		Client.ConnectAsync(identity, cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
