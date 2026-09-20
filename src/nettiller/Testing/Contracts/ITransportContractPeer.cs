// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The device on the other end of a transport under test, driven by a scenario: it pushes bytes to the transport, closes the connection in the ways a device does, stops listening,
/// and records what the transport wrote.
/// </summary>
/// <remarks>
/// <para>
/// Text is encoded as UTF-8. Every call that sends delivers its data as a packet of its own, in the order of the calls, and none of them waits for the transport to read it. A peer whose
/// transport has already closed the connection ignores what it is told to send instead of failing, because a scenario that floods a transport expects to be cut off.
/// </para>
/// <para>
/// A peer exposes no type of the library behind the transport.
/// </para>
/// </remarks>
public interface ITransportContractPeer
{
	/// <summary>Sends text to the transport.</summary>
	/// <param name="text">The text, sent as one packet (or several when it is large).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the text has been handed to the connection.</returns>
	ValueTask SendAsync(string text, CancellationToken cancellationToken);

	/// <summary>Sends bytes to the transport, each part as a separate packet with a pause between them, so that the transport receives a character or an escape sequence in pieces.</summary>
	/// <param name="parts">The parts, in order.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the last part has been handed to the connection.</returns>
	/// <remarks>Used only when <see cref="TransportContractCapabilities.SupportsBinaryInput"/> is <see langword="true"/>.</remarks>
	ValueTask SendPartsAsync(IReadOnlyList<byte[]> parts, CancellationToken cancellationToken);

	/// <summary>Sends text to the transport after a delay, and returns at once.</summary>
	/// <param name="delay">The delay, measured on the clock of the session.</param>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the delivery has been scheduled.</returns>
	ValueTask SendAfterAsync(TimeSpan delay, string text, CancellationToken cancellationToken);

	/// <summary>Sends a text repeated many times as fast as the connection takes it, without waiting for the transport to read.</summary>
	/// <param name="unit">The text that is repeated.</param>
	/// <param name="count">How many times.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when everything was sent or the transport closed the connection.</returns>
	ValueTask FloodAsync(string unit, long count, CancellationToken cancellationToken);

	/// <summary>Ends the connection the way a device does when the user logs out: an orderly end after the data already sent.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the end was signalled.</returns>
	ValueTask CloseAsync(CancellationToken cancellationToken);

	/// <summary>Ends the connection the way a device does when it crashes or the network drops it: abruptly, with no orderly end.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection was cut.</returns>
	ValueTask DropAsync(CancellationToken cancellationToken);

	/// <summary>Stops consuming what the transport writes, so that a large enough write blocks on flow control.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the peer has stopped reading.</returns>
	/// <remarks>Used only when <see cref="TransportContractCapabilities.SupportsStalledPeer"/> is <see langword="true"/>.</remarks>
	ValueTask PauseReadingAsync(CancellationToken cancellationToken);

	/// <summary>Waits until the peer has received a number of characters from the transport.</summary>
	/// <param name="minimumLength">The number of characters (UTF-16 code units of the decoded text) to wait for.</param>
	/// <param name="timeout">The longest time to wait, in real time.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns everything the peer has received so far, decoded as UTF-8; it has fewer than <paramref name="minimumLength"/> characters only when the time ran out.</returns>
	ValueTask<string> WaitForReceivedAsync(int minimumLength, TimeSpan timeout, CancellationToken cancellationToken);
}
