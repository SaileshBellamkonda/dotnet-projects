// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The device side of a loopback Telnet connection: a listener that accepts one client and lets a test send bytes, read what the client sent, and close the connection in the ways a device does.
/// </summary>
internal sealed class LoopbackDevice : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

	private Task<TcpClient>? _accept;

	private TcpClient? _client;

	/// <summary>Initializes a new instance of the <see cref="LoopbackDevice"/> class and starts listening.</summary>
	internal LoopbackDevice()
	{
		_listener.Start();
	}

	/// <summary>Gets the port the device listens on.</summary>
	/// <value>An ephemeral port.</value>
	internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>Gets whether a client is waiting to be accepted.</summary>
	/// <value><see langword="true"/> when a connection is pending.</value>
	internal bool HasPendingConnection => _listener.Pending();

	/// <summary>Accepts the client, once.</summary>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The stream of the accepted connection.</returns>
	internal async Task<NetworkStream> AcceptAsync(CancellationToken cancellationToken)
	{
		_accept ??= _listener.AcceptTcpClientAsync(cancellationToken).AsTask();
		_client = await _accept.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

		// Small sends must leave at once: a scenario that splits a character over two packets would otherwise see the packets merged.
		_client.NoDelay = true;
		return _client.GetStream();
	}

	/// <summary>Reads exactly a number of bytes from the client.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="count">The number of bytes.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The bytes.</returns>
	internal static async Task<byte[]> ReadExactlyAsync(NetworkStream stream, int count, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(10));
		byte[] buffer = new byte[count];
		await stream.ReadExactlyAsync(buffer, deadline.Token);
		return buffer;
	}

	/// <summary>Reads what arrives within a short window, to show that something did not arrive.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="window">How long to wait for the first byte.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The bytes that arrived; empty when none did, or when the client closed.</returns>
	internal static async Task<byte[]> ReadWithinAsync(NetworkStream stream, TimeSpan window, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(window);
		byte[] buffer = new byte[4096];
		try
		{
			int read = await stream.ReadAsync(buffer, deadline.Token);
			return buffer[..read];
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return [];
		}
		catch (IOException)
		{
			return [];
		}
	}

	/// <summary>Reads until the client closes its end or an error ends the connection.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns><see langword="true"/> when the end was reached in time.</returns>
	internal static async Task<bool> ReadsToTheEndAsync(NetworkStream stream, TimeSpan timeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		byte[] buffer = new byte[4096];
		try
		{
			while (await stream.ReadAsync(buffer, deadline.Token) > 0)
			{
			}

			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return false;
		}
		catch (IOException)
		{
			return true;
		}
	}

	/// <summary>Ends the sending direction in an orderly way: the client reads what was sent and then the end of the stream, and the device can still receive.</summary>
	internal void ShutdownSend() => _client?.Client.Shutdown(SocketShutdown.Send);

	/// <summary>Closes the connection with a reset instead of an orderly close.</summary>
	internal void Reset()
	{
		if (_client is { } client)
		{
			client.LingerState = new LingerOption(true, 0);
			client.Dispose();
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		_listener.Dispose();
		_client?.Dispose();
		return ValueTask.CompletedTask;
	}
}

/// <summary>
/// A client transport and the device side of its connection.
/// </summary>
/// <param name="Transport">The client transport.</param>
/// <param name="Server">The stream of the device side.</param>
internal sealed record TelnetSession(IDeviceTransport Transport, NetworkStream Server) : IAsyncDisposable
{
	/// <inheritdoc/>
	public ValueTask DisposeAsync() => Transport.DisposeAsync();
}

/// <summary>
/// Builds the requests and factories of the Telnet scenarios.
/// </summary>
internal static class TelnetHarness
{
	/// <summary>Creates a request for a Telnet device.</summary>
	/// <param name="port">The port of the device.</param>
	/// <param name="maxBufferedOutputLength">The limit on text that waits to be read; <see langword="null"/> for the default.</param>
	/// <param name="encoding">The text encoding; <see langword="null"/> for UTF-8.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	/// <param name="timeProvider">The time source; <see langword="null"/> for the system clock.</param>
	/// <param name="connectionTimeout">The connection timeout; <see langword="null"/> for 10 seconds.</param>
	/// <returns>The request.</returns>
	internal static DeviceTransportRequest Request(int port, int? maxBufferedOutputLength = null, Encoding? encoding = null, ILogger? logger = null, TimeProvider? timeProvider = null, TimeSpan? connectionTimeout = null) =>
		new()
		{
			Host = "127.0.0.1",
			Port = port,
			DeviceType = "cisco_ios",
			ConnectionTimeout = connectionTimeout ?? TimeSpan.FromSeconds(10),
			SessionCloseTimeout = TimeSpan.FromSeconds(5),
			MaxBufferedOutputLength = maxBufferedOutputLength ?? new NetTillerOptions().MaxBufferedOutputLength,
			Encoding = encoding ?? Encoding.UTF8,
			Logger = logger,
			TimeProvider = timeProvider ?? TimeProvider.System,
		};

	/// <summary>Creates a factory with Telnet switched on.</summary>
	/// <returns>The factory.</returns>
	internal static TelnetTransportFactory AllowedFactory() => new(static () => new TelnetOptions { Allow = true });

	/// <summary>Connects to a device with Telnet switched on and accepts the connection on the device side.</summary>
	/// <param name="device">The device.</param>
	/// <param name="request">The request; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token that abandons the connect.</param>
	/// <returns>The client transport and the stream of the device side.</returns>
	internal static async Task<TelnetSession> ConnectAsync(LoopbackDevice device, DeviceTransportRequest? request, CancellationToken cancellationToken)
	{
		IDeviceTransport transport = await AllowedFactory().CreateAsync(request ?? Request(device.Port), cancellationToken);
		NetworkStream server = await device.AcceptAsync(cancellationToken);
		return new TelnetSession(transport, server);
	}

	/// <summary>Reads the text of a transport until it holds at least a number of characters or the transport ends.</summary>
	/// <param name="transport">The transport.</param>
	/// <param name="minimumLength">The number of characters to wait for.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The text read.</returns>
	internal static async Task<string> ReadTextAsync(IDeviceTransport transport, int minimumLength, CancellationToken cancellationToken)
	{
		StringBuilder text = new();
		while (text.Length < minimumLength && await transport.WaitForDataAsync(TimeSpan.FromSeconds(10), cancellationToken))
		{
			_ = text.Append(transport.ReadAvailable());
		}

		return text.ToString();
	}

	/// <summary>Polls a condition until it holds or the time is up.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when the condition held in time.</returns>
	internal static async Task<bool> PollAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (!condition())
		{
			if (watch.Elapsed >= timeout)
			{
				return condition();
			}

			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
		}

		return true;
	}
}
