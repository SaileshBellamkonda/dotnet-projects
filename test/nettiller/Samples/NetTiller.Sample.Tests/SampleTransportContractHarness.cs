// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Runs the transport contract against the sample transport, connected to a raw loopback device that plays the other end of the wire: it prints nothing of its own and does what the scenario tells it.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios see the transport through <see cref="IDeviceTransport"/> only, opened through the factory of the sample, and the device through <see cref="LoopbackDevice"/>, which a host can use as well: the harness
/// reaches nothing that is not public. The close limit is five seconds and the clock is the system clock.
/// </para>
/// <para>
/// <b>Capabilities.</b> Every optional behaviour of the contract applies to the sample, so the harness clears none of them and no scenario is skipped. A wait blocks on the real clock (<c>WaitsInRealTime</c>); the device sends
/// bytes of its choice and the inbox reassembles split characters (<c>SupportsBinaryInput</c>); the inbox bounds the output (<c>BoundsBufferedOutput</c>); the transport is <see cref="IAbortableTransport"/>
/// (<c>IsAbortable</c>); the wire has a bounded window of unread writes, so a device that stops reading blocks a write (<c>SupportsStalledPeer</c>); and a write gate serializes the writers (<c>SupportsConcurrentUse</c>).
/// The one statement that is narrower than the default is the write after a close: the sample documents <see cref="DeviceConnectionException"/> for it, and only that.
/// </para>
/// </remarks>
internal sealed class SampleTransportContractHarness : ITransportContractHarness
{
	/// <summary>The host of the request; the loopback device has no address, but the request needs one.</summary>
	internal const string HOST = "loopback.example.com";

	/// <summary>The port of the request; the sample is shaped like a TCP service, so the request needs a port from 1 to 65535.</summary>
	internal const int PORT = 4000;

	// The default of the library for the limit of the buffered output (the constant is not public, the documentation of the request names the value).
	private const int DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH = 16 * 1024 * 1024;

	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(5);

	/// <inheritdoc/>
	public TransportContractCapabilities Capabilities { get; } = new()
	{
		CloseBound = _closeLimit,
		IsWriteAfterCloseFailure = static failure => failure is DeviceConnectionException,
	};

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the transport and disposes it; the caller owns the session.")]
	public async ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options);

		LoopbackDevice device = new(prompt: null);
		SampleTransportFactory factory = new(device);
		DeviceTransportRequest request = new()
		{
			Host = HOST,
			Port = PORT,
			DeviceType = SampleNames.DEVICE_TYPE,
			SessionCloseTimeout = _closeLimit,
			MaxBufferedOutputLength = options.MaxBufferedChars ?? DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH,
		};

		IDeviceTransport transport = await factory.CreateAsync(request, cancellationToken);
		return new Session(device, transport);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private sealed class Session(LoopbackDevice device, IDeviceTransport transport) : ITransportContractSession, ITransportContractPeer
	{
		private static readonly TimeSpan _partPause = TimeSpan.FromMilliseconds(10);

		private const int PACKET_BYTES = 16 * 1024;

		private readonly CancellationTokenSource _shutdown = new();

		private readonly ConcurrentBag<Task> _scheduled = [];

		public IDeviceTransport Transport => transport;

		public ITransportContractPeer Peer => this;

		public TimeProvider TimeProvider => TimeProvider.System;

		public ValueTask SendAsync(string text, CancellationToken cancellationToken)
		{
			_ = device.Send(text);
			return ValueTask.CompletedTask;
		}

		public async ValueTask SendPartsAsync(IReadOnlyList<byte[]> parts, CancellationToken cancellationToken)
		{
			foreach (byte[] part in parts)
			{
				_ = device.Send(part);
				await Task.Delay(_partPause, cancellationToken);
			}
		}

		public ValueTask SendAfterAsync(TimeSpan delay, string text, CancellationToken cancellationToken)
		{
			_scheduled.Add(Task.Run(
				async () =>
				{
					try
					{
						await Task.Delay(delay, _shutdown.Token);
						_ = device.Send(text);
					}
					catch (OperationCanceledException)
					{
						// The session ended before the text was due.
					}
				},
				CancellationToken.None));
			return ValueTask.CompletedTask;
		}

		public ValueTask FloodAsync(string unit, long count, CancellationToken cancellationToken)
		{
			foreach (byte[] packet in TransportContractFlood.Packets(unit, count, PACKET_BYTES))
			{
				if (!device.Send(packet))
				{
					break;
				}
			}

			return ValueTask.CompletedTask;
		}

		public ValueTask CloseAsync(CancellationToken cancellationToken)
		{
			device.Close();
			return ValueTask.CompletedTask;
		}

		public ValueTask DropAsync(CancellationToken cancellationToken)
		{
			device.Drop();
			return ValueTask.CompletedTask;
		}

		public ValueTask PauseReadingAsync(CancellationToken cancellationToken)
		{
			device.StopReading();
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
					string received = device.Received;
					if (received.Length >= minimumLength)
					{
						return received;
					}

					await Task.Delay(TimeSpan.FromMilliseconds(5), deadline.Token);
				}
			}
			catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
			{
				return device.Received;
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _shutdown.CancelAsync();
			await transport.DisposeAsync();
			_ = await Task.WhenAny(Task.WhenAll(_scheduled), Task.Delay(TimeSpan.FromSeconds(2)));
			_shutdown.Dispose();
		}
	}
}
