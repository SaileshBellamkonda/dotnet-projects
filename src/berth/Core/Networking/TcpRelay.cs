#nullable enable

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Forwards the TCP connections of one address of the host to another.
/// </summary>
internal sealed class TcpRelay : IAsyncDisposable
{
	private readonly CancellationTokenSource _stop = new();

	private readonly ConcurrentDictionary<Task, bool> _connections = new();

	private readonly TcpListener _listener;

	private readonly IPEndPoint _target;

	private readonly Task _accepting;

	private int _disposed;

	private TcpRelay(TcpListener listener, IPEndPoint target)
	{
		_listener = listener;
		_target = target;
		_accepting = AcceptAsync();
	}

	/// <summary>
	/// Gets the port the relay listens on.
	/// </summary>
	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>
	/// Listens on one address, on the first free port of a range.
	/// </summary>
	/// <param name="address">The address to listen on; never every interface.</param>
	/// <param name="firstPort">The first port to try; 0 lets the system choose.</param>
	/// <param name="portCount">How many ports to try.</param>
	/// <param name="target">Where the connections go.</param>
	/// <returns>The relay.</returns>
	/// <exception cref="ArgumentException">The address stands for every interface.</exception>
	/// <exception cref="InvalidOperationException">No port of the range is free.</exception>
	public static TcpRelay Start(IPAddress address, int firstPort, int portCount, IPEndPoint target)
	{
		ArgumentNullException.ThrowIfNull(address);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentOutOfRangeException.ThrowIfLessThan(portCount, 1);

		if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
		{
			throw new ArgumentException("A relay listens on one address, not on every interface.", nameof(address));
		}

		SocketException? failure = null;

		for (int port = firstPort; port < firstPort + portCount; port++)
		{
			TcpListener listener = new(address, port);
			listener.Server.ExclusiveAddressUse = true;

			try
			{
				listener.Start();
				return new TcpRelay(listener, target);
			}
			catch (SocketException exception)
			{
				listener.Dispose();
				failure = exception;
			}
		}

		throw new InvalidOperationException($"No port from {firstPort} to {firstPort + portCount - 1} is free on {address}.", failure);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await _stop.CancelAsync()
			.ConfigureAwait(false);

		_listener.Dispose();

		await _accepting
			.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		await Task.WhenAll(_connections.Keys)
			.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		_stop.Dispose();
	}

	private async Task AcceptAsync()
	{
		while (!_stop.IsCancellationRequested)
		{
			TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token)
				.ConfigureAwait(false);

			Task connection = ForwardAsync(client);
			_connections[connection] = true;
			_ = connection.ContinueWith(finished => _connections.TryRemove(finished, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		}
	}

	private async Task ForwardAsync(TcpClient client)
	{
		using TcpClient target = new(_target.AddressFamily);

		try
		{
			using (client)
			{
				await target.ConnectAsync(_target, _stop.Token)
					.ConfigureAwait(false);

				// A TcpClient hands out no stream once its socket was shut down, which the first copy to end does.
				NetworkStream clientStream = client.GetStream();
				NetworkStream targetStream = target.GetStream();

				await Task.WhenAll(CopyAsync(clientStream, targetStream), CopyAsync(targetStream, clientStream))
					.ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
		{
			// Disposing the clients tells both ends.
		}
	}

	private async Task CopyAsync(NetworkStream from, NetworkStream to)
	{
		try
		{
			await from.CopyToAsync(to, _stop.Token)
				.ConfigureAwait(false);

			// The sender has finished; the other direction stays open.
			to.Socket.Shutdown(SocketShutdown.Send);
		}
		catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
		{
			from.Socket.Close();
			to.Socket.Close();
		}
	}
}
