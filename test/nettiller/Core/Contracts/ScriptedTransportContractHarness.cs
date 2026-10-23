// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Runs the transport contract against <see cref="ScriptedDeviceTransport"/>, the hermetic stand-in for a device that the session tests use.
/// </summary>
/// <remarks>
/// The double is a text-level simulator on a fake clock, not a connection: it returns from every wait at once (advancing the clock itself), has no decoder, no buffer limit, no abort and no
/// threading. The harness states that in its capabilities, so the scenarios that need those behaviours are reported as skipped, with the reason, and the rest run for real. The device is given an
/// empty responder so that it echoes nothing and prints no prompt: the scenarios decide what the device sends.
/// </remarks>
internal sealed class ScriptedTransportContractHarness : ITransportContractHarness
{
	/// <inheritdoc/>
	public TransportContractCapabilities Capabilities { get; } = new()
	{
		WaitsInRealTime = false,
		SupportsBinaryInput = false,
		BoundsBufferedOutput = false,
		IsAbortable = false,
		SupportsStalledPeer = false,
		SupportsConcurrentUse = false,

		// The double reports a write on a closed channel as an I/O error, and one on a disposed transport as an object-disposed error; the real carriers throw DeviceConnectionException.
		IsWriteAfterCloseFailure = static failure => failure is IOException or ObjectDisposedException,
	};

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the transport and disposes it; the caller owns the session.")]
	public ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options);

		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = new(time) { Responder = static _ => [] };
		return ValueTask.FromResult<ITransportContractSession>(new Session(transport, time));
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private sealed class Session(ScriptedDeviceTransport transport, ManualTimeProvider time) : ITransportContractSession, ITransportContractPeer
	{
		public IDeviceTransport Transport => transport;

		public ITransportContractPeer Peer => this;

		public TimeProvider TimeProvider => time;

		public ValueTask SendAsync(string text, CancellationToken cancellationToken)
		{
			_ = transport.Emit(text);
			return ValueTask.CompletedTask;
		}

		public ValueTask SendAfterAsync(TimeSpan delay, string text, CancellationToken cancellationToken)
		{
			_ = transport.EmitAfter(delay, text);
			return ValueTask.CompletedTask;
		}

		public ValueTask SendPartsAsync(IReadOnlyList<byte[]> parts, CancellationToken cancellationToken) =>
			throw new NotSupportedException("The scripted double is text-level and has no decoder.");

		public ValueTask FloodAsync(string unit, long count, CancellationToken cancellationToken) =>
			throw new NotSupportedException("The scripted double has no buffer limit.");

		public ValueTask CloseAsync(CancellationToken cancellationToken)
		{
			transport.Close();
			return ValueTask.CompletedTask;
		}

		public ValueTask DropAsync(CancellationToken cancellationToken) => CloseAsync(cancellationToken);

		public ValueTask PauseReadingAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException("The scripted double has no flow control.");

		public ValueTask<string> WaitForReceivedAsync(int minimumLength, TimeSpan timeout, CancellationToken cancellationToken) =>
			ValueTask.FromResult(string.Concat(transport.Writes));

		public ValueTask DisposeAsync() => transport.DisposeAsync();
	}
}
