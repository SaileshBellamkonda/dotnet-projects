// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Opens a <see cref="ReplayTransport"/> for the scenarios of the transport contract, on a manual clock that the transport advances itself while it waits.
/// </summary>
/// <remarks>
/// The scenarios send text of their own choosing at times of their own choosing and write text that no recording expects. The transport is therefore opened over a recording that expects every line (one template that matches any line, in fuzzy mode), and the peer
/// is the device side of the transport: text the scenario sends is emitted, a close is the close of the device, and what the device received is what the transport lists as written. The transport has no decoder of its own (it takes text), no real-time wait, no flow
/// control, no abort and no concurrent use, which the capabilities say.
/// </remarks>
internal sealed class ReplayTransportContractHarness : ITransportContractHarness
{
	/// <inheritdoc/>
	public TransportContractCapabilities Capabilities { get; } = new()
	{
		WaitsInRealTime = false,
		SupportsBinaryInput = false,
		IsAbortable = false,
		SupportsStalledPeer = false,
		SupportsConcurrentUse = false,
	};

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the transport and disposes it; the caller owns the session.")]
	public ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options);

		SessionRecording anyLine = new()
		{
			Session = new TranscriptSessionInfo { SessionId = Guid.Empty, DeviceType = "generic" },
			Entries = [new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Write, "(?s).*\n")],
		};
		ManualTimeProvider time = new();
		ReplayTransport transport = new(anyLine, ReplayMode.Fuzzy, time, SecretMasker.Empty, options.MaxBufferedChars ?? 16 * 1024 * 1024);
		return ValueTask.FromResult<ITransportContractSession>(new Session(transport, time));
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private sealed class Session(ReplayTransport transport, ManualTimeProvider time) : ITransportContractSession, ITransportContractPeer
	{
		public IDeviceTransport Transport => transport;

		public ITransportContractPeer Peer => this;

		public TimeProvider TimeProvider => time;

		public ValueTask SendAsync(string text, CancellationToken cancellationToken)
		{
			transport.Emit(text);
			return ValueTask.CompletedTask;
		}

		public ValueTask SendAfterAsync(TimeSpan delay, string text, CancellationToken cancellationToken)
		{
			transport.EmitAfter(delay, text);
			return ValueTask.CompletedTask;
		}

		public ValueTask SendPartsAsync(IReadOnlyList<byte[]> parts, CancellationToken cancellationToken) =>
			throw new NotSupportedException("The replay transport takes text and has no decoder.");

		public ValueTask FloodAsync(string unit, long count, CancellationToken cancellationToken)
		{
			for (long sent = 0; sent < count; sent++)
			{
				transport.Emit(unit);
			}

			return ValueTask.CompletedTask;
		}

		public ValueTask CloseAsync(CancellationToken cancellationToken)
		{
			transport.Close();
			return ValueTask.CompletedTask;
		}

		public ValueTask DropAsync(CancellationToken cancellationToken) => CloseAsync(cancellationToken);

		public ValueTask PauseReadingAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The replay transport has no flow control.");

		public ValueTask<string> WaitForReceivedAsync(int minimumLength, TimeSpan timeout, CancellationToken cancellationToken) =>
			ValueTask.FromResult(string.Concat(transport.Writes));

		public ValueTask DisposeAsync() => transport.DisposeAsync();
	}
}
