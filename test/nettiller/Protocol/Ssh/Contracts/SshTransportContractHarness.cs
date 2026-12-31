// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Runs the transport contract against the SSH shell transport, connected to the in-process server with a raw shell: the server plays a device that only sends what a scenario tells it to and
/// records what it receives.
/// </summary>
/// <remarks>
/// The scenarios see the transport through <see cref="IDeviceTransport"/> only: it is opened through the factory of the package, with a password login and a pinned host key. The close limit is
/// five seconds and the clock is the system clock, because the transport waits on a real connection.
/// </remarks>
internal sealed class SshTransportContractHarness : ITransportContractHarness
{
	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(5);

	/// <inheritdoc/>
	public TransportContractCapabilities Capabilities { get; } = new() { CloseBound = _closeLimit };

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the server and the transport; on a failed open the server is disposed here.")]
	public async ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options);

		CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { RawShell = true }, cancellationToken: cancellationToken);
		try
		{
			DeviceTransportRequest request = SshHarness.Request(server, options.MaxBufferedChars, closeTimeout: _closeLimit);
			IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(request, cancellationToken);
			CarrierServer.ShellPeer shell = server.Shell ?? throw new InvalidOperationException("The server did not open a raw shell for the transport.");
			return new Session(server, transport, shell);
		}
		catch
		{
			await server.DisposeAsync();
			throw;
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private sealed class Session(CarrierServer server, IDeviceTransport transport, CarrierServer.ShellPeer shell) : ITransportContractSession, ITransportContractPeer
	{
		private const int PACKET_BYTES = 16 * 1024;

		private static readonly TimeSpan _partPause = TimeSpan.FromMilliseconds(40);

		private readonly CancellationTokenSource _shutdown = new();

		private readonly ConcurrentBag<Task> _scheduled = [];

		public IDeviceTransport Transport => transport;

		public ITransportContractPeer Peer => this;

		public TimeProvider TimeProvider => TimeProvider.System;

		public async ValueTask SendAsync(string text, CancellationToken cancellationToken) =>
			_ = await shell.SendAsync(Encoding.UTF8.GetBytes(text), cancellationToken);

		public async ValueTask SendPartsAsync(IReadOnlyList<byte[]> parts, CancellationToken cancellationToken)
		{
			foreach (byte[] part in parts)
			{
				_ = await shell.SendAsync(part, cancellationToken);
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
						_ = await shell.SendAsync(bytes, CancellationToken.None);
					}
					catch (OperationCanceledException)
					{
						// The session ended before the text was due.
					}
				},
				CancellationToken.None));
			return ValueTask.CompletedTask;
		}

		public async ValueTask FloodAsync(string unit, long count, CancellationToken cancellationToken) =>
			await Task.Run(
				async () =>
				{
					foreach (byte[] packet in TransportContractFlood.Packets(unit, count, PACKET_BYTES))
					{
						if (!await shell.SendAsync(packet, cancellationToken))
						{
							break;
						}
					}
				},
				cancellationToken);

		public async ValueTask CloseAsync(CancellationToken cancellationToken) => await shell.CloseAsync(cancellationToken);

		public ValueTask DropAsync(CancellationToken cancellationToken)
		{
			_ = server.DisconnectAll();
			return ValueTask.CompletedTask;
		}

		public ValueTask PauseReadingAsync(CancellationToken cancellationToken)
		{
			shell.PauseReading();
			return ValueTask.CompletedTask;
		}

		public async ValueTask<string> WaitForReceivedAsync(int minimumLength, TimeSpan timeout, CancellationToken cancellationToken)
		{
			using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			deadline.CancelAfter(timeout);
			string received = string.Empty;
			try
			{
				while (true)
				{
					byte[] bytes = shell.ReceivedBytes();
					if (bytes.Length >= minimumLength)
					{
						received = Encoding.UTF8.GetString(bytes);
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
				return Encoding.UTF8.GetString(shell.ReceivedBytes());
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _shutdown.CancelAsync();
			shell.ResumeReading();
			await transport.DisposeAsync();
			await server.DisposeAsync();
			_ = await Task.WhenAny(Task.WhenAll(_scheduled), Task.Delay(TimeSpan.FromSeconds(2)));
			_shutdown.Dispose();
		}
	}
}
