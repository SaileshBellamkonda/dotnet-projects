// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>The client library over a known-host store of the consumer, connected to a <see cref="QueueListener"/>.</summary>
internal sealed class StoreClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public StoreClient(QueueListener listener, ISshKnownHostStore hosts)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(ServerHost.OWNER, new Connector(listener)));
		builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(ServerHost.OWNER, hosts));
		_provider = services.BuildServiceProvider();
	}

	public ValueTask<ISshConnection> ConnectAsync(string user, SshCredentialSet credentials, CancellationToken cancellationToken) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity { HostName = "server.example", Port = 22, UserName = user, Credentials = credentials },
			cancellationToken);

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	private sealed class Connector(QueueListener listener) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshCarrier>(listener.Connect());
	}
}
