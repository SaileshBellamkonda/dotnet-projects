// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.Samples;

/// <summary>
/// A TCP server on the loopback address that sends back what it receives: what the tunnels of the sample lead to.
/// </summary>
internal sealed class EchoServer : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Task _serving;

	/// <summary>Initializes a new instance of the <see cref="EchoServer"/> class and starts it.</summary>
	public EchoServer()
	{
		_listener.Start();
		Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
		_serving = ServeAsync(_stop.Token);
	}

	/// <summary>Gets the port the server listens on.</summary>
	/// <value>A port the system chose.</value>
	public int Port { get; }

	/// <summary>Stops the server.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync().ConfigureAwait(false);
		await _serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_listener.Dispose();
		_stop.Dispose();
	}

	private static async Task EchoAsync(TcpClient client, CancellationToken cancellationToken)
	{
		using (client)
		{
			NetworkStream stream = client.GetStream();
			await stream.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task ServeAsync(CancellationToken cancellationToken)
	{
		List<Task> clients = [];

		try
		{
			while (true)
			{
				clients.Add(EchoAsync(await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false), cancellationToken));
			}
		}
		finally
		{
			await Task.WhenAll(clients).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}
}
