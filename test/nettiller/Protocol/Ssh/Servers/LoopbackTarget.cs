// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A plain TCP server on the loopback interface for the scenarios that need a target behind the SSH server: it echoes every byte back, or it accepts and says nothing.
/// </summary>
internal sealed class LoopbackTarget : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

	private readonly CancellationTokenSource _shutdown = new();

	private readonly ConcurrentBag<TcpClient> _clients = [];

	private readonly bool _echo;

	private int _accepted;

	/// <summary>Initializes a new instance of the <see cref="LoopbackTarget"/> class and starts listening.</summary>
	/// <param name="echo"><see langword="true"/> to echo what is received; <see langword="false"/> to accept connections and stay silent.</param>
	internal LoopbackTarget(bool echo)
	{
		_echo = echo;
		_listener.Start();
		_ = Task.Run(AcceptLoopAsync);
	}

	/// <summary>Gets the port the target listens on.</summary>
	/// <value>An ephemeral port.</value>
	internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>Gets the number of connections accepted.</summary>
	/// <value>A count.</value>
	internal int Accepted => Volatile.Read(ref _accepted);

	/// <summary>Reads what the peers of a silent target sent until each of them closed its connection.</summary>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when every accepted connection was closed by its peer.</returns>
	internal async Task WaitForPeersToCloseAsync(CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[1024];
		foreach (TcpClient client in _clients)
		{
			try
			{
				while (await client.GetStream().ReadAsync(buffer, cancellationToken) > 0)
				{
				}
			}
			catch (Exception ex) when (ex is SocketException or IOException)
			{
				// A reset is a close as well.
				_ = ex;
			}
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_shutdown.Cancel();
		_listener.Dispose();
		foreach (TcpClient client in _clients)
		{
			client.Dispose();
		}

		_shutdown.Dispose();
	}

	private async Task AcceptLoopAsync()
	{
		try
		{
			while (!_shutdown.IsCancellationRequested)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(_shutdown.Token);
				_ = Interlocked.Increment(ref _accepted);
				_clients.Add(client);
				if (_echo)
				{
					_ = Task.Run(() => EchoAsync(client));
				}
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			_ = ex;
		}
	}

	private async Task EchoAsync(TcpClient client)
	{
		try
		{
			NetworkStream stream = client.GetStream();
			byte[] buffer = new byte[8192];
			while (true)
			{
				int read = await stream.ReadAsync(buffer, _shutdown.Token);
				if (read <= 0)
				{
					break;
				}

				await stream.WriteAsync(buffer.AsMemory(0, read), _shutdown.Token);
			}

			client.Client.Shutdown(SocketShutdown.Send);
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
		{
			_ = ex;
		}
	}
}
