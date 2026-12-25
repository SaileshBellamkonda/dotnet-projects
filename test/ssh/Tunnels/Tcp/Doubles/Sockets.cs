// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>What the tests do with real sockets, all of it on this machine.</summary>
internal static class Sockets
{
	public static async Task<TcpClient> ConnectAsync(IPAddress address, int port, CancellationToken cancellationToken)
	{
		TcpClient client = new(address.AddressFamily);

		try
		{
			await client.ConnectAsync(address, port, cancellationToken);
		}
		catch
		{
			client.Dispose();
			throw;
		}

		return client;
	}

	public static async Task<bool> CanConnectAsync(IPAddress address, int port, CancellationToken cancellationToken)
	{
		try
		{
			using TcpClient client = await ConnectAsync(address, port, cancellationToken);

			return true;
		}
		catch (SocketException)
		{
			return false;
		}
	}

	/// <summary>Writes a few bytes and reads as many back.</summary>
	public static async Task AssertEchoAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] sent = Encoding.ASCII.GetBytes("through the tunnel");
		byte[] received = new byte[sent.Length];
		await stream.WriteAsync(sent, cancellationToken);
		await stream.FlushAsync(cancellationToken);
		await stream.ReadExactlyAsync(received, cancellationToken);

		Assert.Equal(sent, received);
	}

	/// <summary>Takes a port that was free a moment ago.</summary>
	public static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	public static void AssertCanListen(int port)
	{
		using TcpListener listener = new(IPAddress.Loopback, port);
		listener.Start();
	}

	/// <summary>Gets an IPv4 address of this machine that is not a loopback one, which stands in for another host.</summary>
	public static IPAddress? ExternalAddress() =>
		NetworkInterface.GetAllNetworkInterfaces()
			.Where(static item => item.OperationalStatus == OperationalStatus.Up && item.NetworkInterfaceType != NetworkInterfaceType.Loopback)
			.SelectMany(static item => item.GetIPProperties().UnicastAddresses)
			.Select(static item => item.Address)
			.FirstOrDefault(static address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address));
}

/// <summary>A TCP server on the loopback address that stands for a forwarding destination.</summary>
internal sealed class TcpTarget : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly ConcurrentBag<Task> _served = [];
	private readonly Func<NetworkStream, CancellationToken, Task> _serve;
	private readonly Task _accepting;
	private int _accepted;

	/// <summary>Starts a target that echoes, or does what <paramref name="serve"/> says and then closes.</summary>
	public TcpTarget(Func<NetworkStream, CancellationToken, Task>? serve = null)
	{
		_serve = serve ?? (static (stream, cancellationToken) => stream.CopyToAsync(stream, cancellationToken));
		_listener.Start();
		_accepting = AcceptAsync();
	}

	public SshForwardingEndpoint Endpoint => new("127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port);

	public int Accepted => Volatile.Read(ref _accepted);

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		await _accepting;
		_listener.Dispose();

		// A connection that the test broke is not a failure of the target.
		await Task.WhenAll(_served).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_stop.Dispose();
	}

	private async Task AcceptAsync()
	{
		try
		{
			while (true)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
				Interlocked.Increment(ref _accepted);
				_served.Add(ServeAsync(client));
			}
		}
		catch (OperationCanceledException)
		{
		}
	}

	private async Task ServeAsync(TcpClient client)
	{
		using (client)
		{
			await _serve(client.GetStream(), _stop.Token);
		}
	}
}
