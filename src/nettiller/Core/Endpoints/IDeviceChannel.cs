// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>One channel opened through <see cref="IDeviceChannelProvider"/>, seen as a byte stream.</summary>
/// <remarks>
/// <para>
/// <see cref="Stream"/> is duplex: reading returns what the remote side sends and writing sends to it. A read returns zero bytes when the remote side has
/// ended its stream. <see cref="CompleteWritingAsync"/> ends the writing direction and leaves the reading direction open.
/// </para>
/// <para>
/// A read or write that is cancelled throws <see cref="OperationCanceledException"/> within a bounded time; an implementation that cannot interrupt a blocked
/// call does it by closing the channel, so a cancelled read can end the channel. A channel whose unread data passed
/// <see cref="DeviceChannelRequest.MaxBufferedBytes"/> is closed by the provider and its next read throws a <see cref="Exceptions.DeviceOutputLimitExceededException"/>.
/// A channel whose connection was lost fails reads and writes with a <see cref="Exceptions.DeviceConnectionException"/>.
/// </para>
/// <para>
/// Disposal is bounded and never throws, and disposing twice is harmless. A channel belongs to whoever opened it and is not shared between threads.
/// </para>
/// </remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public interface IDeviceChannel : IAsyncDisposable
{
	/// <summary>Gets the kind of the channel.</summary>
	/// <value>The kind it was opened as.</value>
	DeviceChannelKind Kind { get; }

	/// <summary>Gets the duplex byte stream of the channel.</summary>
	/// <value>A stream that supports reading and writing; its reads and writes observe cancellation.</value>
	Stream Stream { get; }

	/// <summary>Gets the error output of a command.</summary>
	/// <value>A readable stream for a <see cref="DeviceChannelKind.Command"/> channel; <see langword="null"/> for the other kinds.</value>
	Stream? ErrorStream { get; }

	/// <summary>Ends the writing direction of the channel.</summary>
	/// <param name="cancellationToken">Cancels the wait.</param>
	/// <returns>A task that completes when the end of the writing direction was sent.</returns>
	/// <remarks>
	/// <para>Writing after this call fails. Calling it twice is harmless.</para>
	/// <para>
	/// Not every channel can end one direction alone. A <see cref="DeviceChannelKind.Forward"/> channel of an implementation that cannot do it ends the whole
	/// channel, so a caller reads the answer first and completes the writing afterwards.
	/// </para>
	/// </remarks>
	ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default);

	/// <summary>Waits until the channel has ended and reports how.</summary>
	/// <param name="cancellationToken">Cancels the wait, which leaves the channel open.</param>
	/// <returns>The exit status or signal of a command channel, or an empty value for the other kinds.</returns>
	/// <remarks>The result is known only when the remote side ends the channel; a caller that needs the status reads the streams to their end first.</remarks>
	ValueTask<DeviceChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default);
}
