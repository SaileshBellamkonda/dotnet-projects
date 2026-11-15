// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Runs the transport contract against the Telnet transport, connected to a loopback listener that plays the device and sends nothing but bytes without Telnet commands.
/// </summary>
/// <remarks>
/// The scenarios see the transport through <see cref="IDeviceTransport"/> only, opened through the factory of the package with Telnet allowed. The close limit is five seconds (the request of
/// <see cref="TelnetHarness"/>) and the clock is the system clock.
/// </remarks>
internal sealed class TelnetTransportContractHarness : ITransportContractHarness
{
	/// <inheritdoc/>
	public TransportContractCapabilities Capabilities { get; } = new() { CloseBound = TimeSpan.FromSeconds(5), EndsLinesWithCarriageReturn = true };

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the device and the transport; on a failed open the device is disposed here.")]
	public async ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options);

		LoopbackDevice device = new();
		try
		{
			TelnetSession connected = await TelnetHarness.ConnectAsync(device, TelnetHarness.Request(device.Port, options.MaxBufferedChars), cancellationToken);
			return new Session(device, connected.Transport, connected.Server);
		}
		catch
		{
			await device.DisposeAsync();
			throw;
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private sealed class Session : ITransportContractSession, ITransportContractPeer
	{
		private static readonly TimeSpan _partPause = TimeSpan.FromMilliseconds(40);

		private const int PACKET_BYTES = 16 * 1024;

		private readonly LoopbackDevice _device;

		private readonly IDeviceTransport _transport;

		private readonly NetworkStream _server;

		private readonly CancellationTokenSource _shutdown = new();

		private readonly ConcurrentBag<Task> _scheduled = [];

		private readonly Lock _sync = new();

		private readonly List<byte> _received = [];

		private readonly Task _pump;

		private TaskCompletionSource? _pause;

		internal Session(LoopbackDevice device, IDeviceTransport transport, NetworkStream server)
		{
			_device = device;
			_transport = transport;
			_server = server;
			_pump = Task.Run(PumpAsync, CancellationToken.None);
		}

		public IDeviceTransport Transport => _transport;

		public ITransportContractPeer Peer => this;

		public TimeProvider TimeProvider => TimeProvider.System;

		public async ValueTask SendAsync(string text, CancellationToken cancellationToken) => await WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);

		public async ValueTask SendPartsAsync(IReadOnlyList<byte[]> parts, CancellationToken cancellationToken)
		{
			foreach (byte[] part in parts)
			{
				_ = await WriteAsync(part, cancellationToken);
				await Task.Delay(_partPause, cancellationToken);
			}
		}

		public ValueTask SendAfterAsync(TimeSpan delay, string text, CancellationToken cancellationToken)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(text);
			_scheduled.Add(Task.Run(
				async () =>
				{
					try
					{
						await Task.Delay(delay, _shutdown.Token);
						_ = await WriteAsync(bytes, _shutdown.Token);
					}
					catch (OperationCanceledException)
					{
						// The session ended before the text was due.
					}
				},
				CancellationToken.None));
			return ValueTask.CompletedTask;
		}

		public async ValueTask FloodAsync(string unit, long count, CancellationToken cancellationToken)
		{
			foreach (byte[] packet in TransportContractFlood.Packets(unit, count, PACKET_BYTES))
			{
				if (!await WriteAsync(packet, cancellationToken))
				{
					return;
				}
			}
		}

		public ValueTask CloseAsync(CancellationToken cancellationToken)
		{
			_device.ShutdownSend();
			return ValueTask.CompletedTask;
		}

		public ValueTask DropAsync(CancellationToken cancellationToken)
		{
			_device.Reset();
			return ValueTask.CompletedTask;
		}

		public ValueTask PauseReadingAsync(CancellationToken cancellationToken)
		{
			_ = Interlocked.CompareExchange(ref _pause, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), null);
			return ValueTask.CompletedTask;
		}

		public async ValueTask<string> WaitForReceivedAsync(int minimumLength, TimeSpan timeout, CancellationToken cancellationToken)
		{
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			deadline.CancelAfter(timeout);
			try
			{
				while (true)
				{
					byte[] bytes = ReceivedBytes();
					if (bytes.Length >= minimumLength)
					{
						string received = Encoding.UTF8.GetString(bytes);
						if (received.Length >= minimumLength)
						{
							return received;
						}
					}

					await Task.Delay(TimeSpan.FromMilliseconds(5), deadline.Token);
				}
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				return Encoding.UTF8.GetString(ReceivedBytes());
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _shutdown.CancelAsync();
			Interlocked.Exchange(ref _pause, null)?.TrySetResult();
			await _transport.DisposeAsync();
			await _device.DisposeAsync();
			_ = await Task.WhenAny(Task.WhenAll([.. _scheduled, _pump]), Task.Delay(TimeSpan.FromSeconds(2)));
			_shutdown.Dispose();
		}

		// Writes to the client; a client that has closed the connection ends the writing instead of failing it.
		private async ValueTask<bool> WriteAsync(byte[] bytes, CancellationToken cancellationToken)
		{
			try
			{
				await _server.WriteAsync(bytes, cancellationToken);
				await _server.FlushAsync(cancellationToken);
				return true;
			}
			catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
			{
				return false;
			}
		}

		private byte[] ReceivedBytes()
		{
			lock (_sync)
			{
				return [.. _received];
			}
		}

		// The device reads what the client writes, unless the scenario paused it: a device that stops reading is how a write ends up blocked on flow control.
		private async Task PumpAsync()
		{
			byte[] buffer = new byte[8192];
			try
			{
				while (true)
				{
					if (Volatile.Read(ref _pause) is { } paused)
					{
						await paused.Task.WaitAsync(_shutdown.Token);
					}

					int read = await _server.ReadAsync(buffer, _shutdown.Token);
					if (read <= 0)
					{
						return;
					}

					lock (_sync)
					{
						_received.AddRange(buffer.AsSpan(0, read));
					}
				}
			}
			catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
			{
				_ = ex;
			}
		}
	}
}
