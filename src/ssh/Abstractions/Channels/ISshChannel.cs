// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// One open channel.
/// </summary>
/// <remarks>
/// <para>
/// Disposing the channel closes it. Data received before the peer's close can still be read. Calls on a channel whose
/// connection has ended fail with <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// One reader and one writer can use a stream of the channel at the same time, and the different streams and
/// <see cref="SendRequestAsync"/> can be used from different threads.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.
/// </para>
/// </remarks>
public interface ISshChannel : IAsyncDisposable
{
	/// <summary>Gets the connection the channel belongs to.</summary>
	/// <value>The connection.</value>
	ISshConnection Connection { get; }

	/// <summary>Gets the channel type.</summary>
	/// <value>The name the channel was opened with.</value>
	string ChannelType { get; }

	/// <summary>Gets the fields the peer sent with the open or with its confirmation.</summary>
	/// <value>Untrusted bytes, valid for as long as the channel.</value>
	ReadOnlyMemory<byte> PeerData { get; }

	/// <summary>Gets the data of the channel as a byte stream.</summary>
	/// <value>
	/// Reading returns zero bytes after the peer's end of file. The peer gets more window only as data is read, so an
	/// unread channel holds its sender back without blocking other channels. Writing waits for window.
	/// </value>
	/// <remarks>
	/// Specification: RFC 4254 sections 5.2 and 5.3.
	/// </remarks>
	Stream Stream { get; }

	/// <summary>Gets a task that completes when the channel is closed on both sides.</summary>
	/// <value>It does not fail.</value>
	Task Closed { get; }

	/// <summary>Gets one kind of extended data as a byte stream.</summary>
	/// <param name="dataType">The data type code, such as <see cref="SshExtendedDataTypes.STANDARD_ERROR"/>.</param>
	/// <returns>
	/// The stream of that type, the same one on every call. Extended data of a type whose stream was never asked for is
	/// discarded, so ask before such data can arrive: before the program is started, or before a handler answers.
	/// </returns>
	Stream GetExtendedDataStream(uint dataType);

	/// <summary>Sends end of file: no more data will be written. The channel stays open for reading.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when written data and the end of file are accepted for sending.</returns>
	ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default);

	/// <summary>Sends a request on the channel.</summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling stops the wait;
	/// the request can still be carried out.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the peer reports success, or when no
	/// reply was wanted.
	/// </returns>
	/// <exception cref="SshException">Thrown when the channel closes before the reply arrives.</exception>
	ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default);
}
