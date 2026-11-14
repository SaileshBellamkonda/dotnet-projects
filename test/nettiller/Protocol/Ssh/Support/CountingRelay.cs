// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A TCP relay on the loopback interface in front of a server, which counts what the clients send. It is how a test sees the keep-alive probes of an SSH client: the SSH server library raises no event for them, and the relay cannot
/// read the encrypted packets, but a connection that nobody uses sends nothing else.
/// </summary>
internal sealed class CountingRelay : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

	private readonly CancellationTokenSource _shutdown = new();

	private readonly CancellationToken _stopped;

	private readonly ConcurrentBag<TcpClient> _sockets = [];

	private readonly int _targetPort;

	private long _clientBytes;

	private int _clientReads;

	private volatile TaskCompletionSource? _serverHeld;

	private volatile TaskCompletionSource? _clientHeld;

	/// <summary>Initializes a new instance of the <see cref="CountingRelay"/> class and starts listening.</summary>
	/// <param name="targetPort">The loopback port of the server that the connections are passed to.</param>
	internal CountingRelay(int targetPort)
	{
		_targetPort = targetPort;
		_stopped = _shutdown.Token;
		_listener.Start();
		_ = Task.Run(AcceptLoopAsync);
	}

	/// <summary>Gets the port the relay listens on.</summary>
	/// <value>An ephemeral port.</value>
	internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>Gets the number of reads that returned bytes of a client.</summary>
	/// <value>A count that only grows; sends that arrive together count once, so it is never more than the number of packets sent.</value>
	internal int ClientReads => Volatile.Read(ref _clientReads);

	/// <summary>Gets the number of bytes the clients sent.</summary>
	/// <value>A count that only grows.</value>
	internal long ClientBytes => Interlocked.Read(ref _clientBytes);

	/// <summary>Stops passing on what the server sends, so whatever waits for an answer of the device keeps waiting.</summary>
	internal void HoldServer() => _serverHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Stops passing on what the client sends, so the sends of the client back up.</summary>
	internal void HoldClient() => _clientHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Passes on both directions again.</summary>
	internal void Resume()
	{
		_ = _serverHeld?.TrySetResult();
		_ = _clientHeld?.TrySetResult();
		_serverHeld = null;
		_clientHeld = null;
	}

	/// <summary>Cuts every connection the relay carries.</summary>
	internal void Cut()
	{
		foreach (TcpClient socket in _sockets)
		{
			socket.Dispose();
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_shutdown.Cancel();
		_listener.Dispose();
		foreach (TcpClient socket in _sockets)
		{
			socket.Dispose();
		}

		_shutdown.Dispose();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Both ends of a connection are kept by the relay, which disposes them when it is disposed.")]
	private async Task AcceptLoopAsync()
	{
		try
		{
			while (!_stopped.IsCancellationRequested)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(_stopped);
				_sockets.Add(client);
				TcpClient server = new() { NoDelay = true };
				_sockets.Add(server);
				await server.ConnectAsync(IPAddress.Loopback, _targetPort, _stopped);
				client.NoDelay = true;
				_ = Task.Run(() => PumpAsync(client, server, fromClient: true));
				_ = Task.Run(() => PumpAsync(server, client, fromClient: false));
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			_ = ex;
		}
	}

	private async Task PumpAsync(TcpClient from, TcpClient to, bool fromClient)
	{
		try
		{
			NetworkStream source = from.GetStream();
			NetworkStream destination = to.GetStream();

			// The socket is taken before the loop: a disposed TcpClient no longer hands it out.
			Socket destinationSocket = to.Client;
			byte[] buffer = new byte[8192];
			int read;
			while ((read = await source.ReadAsync(buffer, _stopped)) > 0)
			{
				// Counted before it is passed on, so a count never lags behind what the server has answered.
				if (fromClient)
				{
					_ = Interlocked.Add(ref _clientBytes, read);
					_ = Interlocked.Increment(ref _clientReads);
				}

				if ((fromClient ? _clientHeld : _serverHeld) is { } held)
				{
					await held.Task.WaitAsync(_stopped);
				}

				await destination.WriteAsync(buffer.AsMemory(0, read), _stopped);
			}

			destinationSocket.Shutdown(SocketShutdown.Send);
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or IOException or ObjectDisposedException or InvalidOperationException)
		{
			// One end of the connection is gone, or the relay is being disposed.
			_ = ex;
		}
	}
}
