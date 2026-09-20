// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// One SSH channel opened through <see cref="ISshChannelProvider"/>, seen as a byte stream.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Stream"/> is duplex: reading returns what the remote side sends (the standard output of a command, the data of a subsystem or a TCP connection) and writing sends to its standard
/// input. A read returns zero bytes when the remote side has ended its stream. <see cref="CompleteWritingAsync"/> ends the writing direction (the end-of-file that tells <c>cat</c> or an SCP sink
/// that the input is complete) without closing the reading direction. <see cref="ErrorStream"/> carries the standard error of a command and is <see langword="null"/> for the other kinds.
/// </para>
/// <para>
/// Cancellation: a read or write that is cancelled throws <see cref="OperationCanceledException"/> within a bounded time. An SSH library that cannot interrupt a blocked call does it by closing
/// the channel, so a cancelled read ends the channel. A channel whose received data reached <see cref="SshChannelOptions.MaxBufferedBytes"/> is closed by the provider and its next read throws a
/// <see cref="DeviceOutputLimitExceededException"/>. A channel whose connection was lost fails reads and writes with a <see cref="DeviceConnectionException"/>.
/// </para>
/// <para>
/// <b>Disposal</b> is bounded and never throws. The owner of the lease closes the connection first and then disposes the channels it handed out, because a library may wait indefinitely on a
/// channel whose connection is still up; a caller that disposes a channel early gets the same bounded behaviour. A channel is owned by whoever opened it and is not shared between threads.
/// </para>
/// </remarks>
public interface ISshChannel : IAsyncDisposable
{
	/// <summary>Gets the kind of the channel.</summary>
	/// <value>The kind it was opened as.</value>
	SshChannelKind Kind { get; }

	/// <summary>Gets the duplex byte stream of the channel.</summary>
	/// <value>A stream that supports reading and writing; its reads and writes observe cancellation.</value>
	Stream Stream { get; }

	/// <summary>Gets the standard error of a command.</summary>
	/// <value>A readable stream for an <see cref="SshChannelKind.Exec"/> channel; <see langword="null"/> for the other kinds.</value>
	Stream? ErrorStream { get; }

	/// <summary>Ends the writing direction of the channel and leaves the reading direction open.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>Writing after this call fails. Calling it twice is harmless.</para>
	/// <para>
	/// Not every channel can end one direction alone. A command channel (<see cref="SshChannelKind.Exec"/>) sends the end-of-file and keeps reading. A TCP connection forwarded through the device
	/// (<see cref="SshChannelKind.DirectTcpIp"/>) cannot be half-closed on the SSH library the package sits on: ending the writing direction ends the whole channel, so a caller reads the answer first and
	/// completes the writing afterwards.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default);

	/// <summary>Waits until the channel has ended and reports how.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the exit status or signal of an exec channel, or an empty value for the other kinds.</returns>
	/// <remarks>
	/// <para>
	/// The result is known only when the remote side ends the channel; a caller that needs the status reads the streams to their end first. Cancelling the wait does not close the channel.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<SshChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default);
}
