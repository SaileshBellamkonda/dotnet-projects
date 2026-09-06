// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// The raw character channel to a device; the seam that makes the engine testable
/// with a scripted fake and lets Telnet or other transports plug in.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DeviceSession"/> is the consumer: it writes commands, polls for the text that is available, and waits for data through this interface, so the engine can be
/// tested against a scripted fake and other transports can be added without touching prompt and mode handling. The SSH and Telnet implementations live in the protocol
/// packages and are opened through <see cref="IDeviceTransportFactory"/>; a transport that can be torn down from another thread also implements
/// <see cref="IAbortableTransport"/>.
/// </para>
/// <para>
/// The session owns its transport and closes it when the session is disposed. A session runs one operation at a time, so an implementation is normally driven by a single
/// reader and writer. The transport delivers text as received; line-feed normalization, ANSI stripping, and logging happen above this layer.
/// </para>
/// <para>
/// The text carries typed commands and device output, either of which can hold a secret, so a transport should not log it. The exchange is recorded by the session log
/// (<see cref="NetTillerOptions.SessionLogDirectory"/>, opt in), which masks secrets.
/// </para>
/// </remarks>
public interface IDeviceTransport : IAsyncDisposable
{
	/// <summary>Gets whether the channel is still open.</summary>
	/// <value><see langword="true"/> while the remote end has not closed the channel.</value>
	bool IsAlive { get; }

	/// <summary>Writes text to the device.</summary>
	/// <param name="data">The text to send.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the data has been written.</returns>
	ValueTask WriteAsync(string data, CancellationToken cancellationToken = default);

	/// <summary>Drains all data currently available without waiting.</summary>
	/// <returns>The decoded text, or the empty string when nothing is available.</returns>
	/// <remarks>
	/// A transport that bounds the text it holds for a reader that does not keep up (the SSH and Telnet transports do, at
	/// <see cref="NetTillerOptions.MaxBufferedOutputLength"/> characters) may throw a <see cref="DeviceOutputLimitExceededException"/> (a
	/// <see cref="DeviceReadException"/>) instead of returning text once it had to discard output.
	/// The exception never contains any of the output.
	/// </remarks>
	string ReadAvailable();

	/// <summary>Waits until data is available, the timeout elapses, or the channel closes.</summary>
	/// <param name="timeout">The maximum time to wait.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns><see langword="true"/> if data is available to read; otherwise <see langword="false"/>.</returns>
	ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default);
}
