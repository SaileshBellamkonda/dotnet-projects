// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// What the SSH sample programs share. Each sample project compiles these files into itself.

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Samples;

/// <summary>
/// An SSH server in a .NET host of its own, listening on a free port of the loopback address.
/// </summary>
internal sealed class SampleServer : IAsyncDisposable
{
	private readonly IHost _host;
	private bool _stopped;

	private SampleServer(IHost host, int port)
	{
		_host = host;
		Port = port;
	}

	/// <summary>Gets the port the server listens on.</summary>
	/// <value>A port the system chose.</value>
	public int Port { get; }

	/// <summary>Gets the services of the server.</summary>
	/// <value>The provider of the host.</value>
	public IServiceProvider Services => _host.Services;

	/// <summary>Builds and starts a server.</summary>
	/// <param name="configure">Adds the host keys, the verifiers, the policies and the handlers.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running server.</returns>
	public static async Task<SampleServer> StartAsync(Action<ISshServerBuilder> configure, CancellationToken cancellationToken = default)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Logging.AddSimpleConsole().SetMinimumLevel(LogLevel.Error);

		LoopbackListener listener = new();
		ISshServerBuilder server = builder.Services.AddSshServer();
		server.UseListener(SampleHosts.OWNER, listener);
		configure(server);

		IHost host = builder.Build();
		await host.StartAsync(cancellationToken).ConfigureAwait(false);

		return new SampleServer(host, listener.Port);
	}

	/// <summary>Disconnects the clients, stops the server and writes what is still queued.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public async ValueTask DisposeAsync()
	{
		if (_stopped)
		{
			return;
		}

		_stopped = true;

		// A cancelled token does not wait for open connections to end by themselves.
		await _host.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);

		if (_host is IAsyncDisposable disposable)
		{
			await disposable.DisposeAsync().ConfigureAwait(false);
		}
		else
		{
			_host.Dispose();
		}
	}

	// The built-in TCP listener on port 0, which notes the port the system chose.
	private sealed class LoopbackListener : ISshServerListenerFactory
	{
		public int Port { get; private set; }

		public async ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
		{
			SshServerListenOptions options = new() { Port = 0, Addresses = { "127.0.0.1" } };
			ISshServerListener listener = await new SshTcpServerListenerFactory(options).ListenAsync(cancellationToken).ConfigureAwait(false);
			// A TCP listener always has a local end point.
			Port = ((IPEndPoint)listener.LocalEndPoint!).Port;

			return listener;
		}
	}
}
