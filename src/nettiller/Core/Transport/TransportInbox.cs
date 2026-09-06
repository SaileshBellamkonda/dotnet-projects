// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Threading.Channels;

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// The thread-safe hand-over point between a transport's receive thread and the session engine: decoded text goes in,
/// the engine drains it and waits for more.
/// </summary>
/// <remarks>
/// <para>
/// A transport creates one inbox per connection, calls <see cref="Push"/> with the bytes of every network read and <see cref="Complete"/> when no more bytes will
/// arrive, and forwards <see cref="ReadAvailable"/> and <see cref="WaitForDataAsync"/> as the read side of its <see cref="IDeviceTransport"/>. The SSH and Telnet
/// packages use this type through the same public members as a transport written by a third party.
/// </para>
/// <para>
/// Bytes are decoded with one stateful <see cref="Decoder"/>, so a multi-byte character split across two network reads is reassembled correctly. Only non-empty text is queued:
/// <see cref="WaitForDataAsync"/> returns <see langword="true"/> exactly when <see cref="ReadAvailable"/> will return something.
/// </para>
/// <para>
/// Once <see cref="Complete"/> has been called, text that was queued earlier can still be drained and waited for; only when
/// the inbox is closed and empty does <see cref="WaitForDataAsync"/> return <see langword="false"/> immediately. That is how a
/// remote close ends every pending wait promptly without losing the output that preceded it.
/// </para>
/// <para>
/// The text that has been pushed but not yet read is bounded (<c>maxQueuedChars</c>; a transport passes
/// <see cref="DeviceTransportRequest.MaxBufferedOutputLength"/> of its request, which is 16 Mi characters unless configured): a device
/// that floods a session nobody is reading must not exhaust memory. The bound never blocks the producer: <see cref="Push"/> runs on the receive thread of the
/// transport (the dedicated <c>nt-ssh-reader</c> thread of the SSH transport, the receive loop of the Telnet transport) and must never block, because a receive thread
/// that is blocked stops draining what the wire library or the socket holds, and the unbounded stream buffer of the SSH library would keep growing meanwhile. When the bound is
/// exceeded the inbox drops the backlog and every later byte, <see cref="IsOverflowed"/> turns <see langword="true"/> (the transport then stops receiving and tears the connection down), and
/// <see cref="ReadAvailable"/> fails with a <see cref="DeviceOutputLimitExceededException"/> that names the limit and none of the output; the session cannot be used further because output was lost.
/// </para>
/// <para>
/// <see cref="Push"/> must be called by one producer at a time (the transport serializes it); every other member is safe to
/// call from any thread. <see cref="ReadAvailable"/> and <see cref="WaitForDataAsync"/> belong to one consumer.
/// </para>
/// </remarks>
public sealed class TransportInbox
{
	private readonly Channel<string> _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
	{
		SingleReader = true,
		AllowSynchronousContinuations = false,
	});

	private readonly Decoder _decoder;

	private readonly TimeProvider _timeProvider;

	private readonly int _maxQueuedChars;

	// Characters pushed and not yet read. It is incremented before the text is queued and decremented after it was read, so it never
	// under-reports what the channel holds.
	private long _queuedChars;

	private int _completedFlag;

	private int _overflowFlag;

	/// <summary>Initializes a new instance of the <see cref="TransportInbox"/> class.</summary>
	/// <param name="encoding">The encoding used to decode incoming bytes.</param>
	/// <param name="timeProvider">The time source that measures wait timeouts.</param>
	/// <param name="maxQueuedChars">The most characters that may be waiting to be read before the inbox gives up; 16 Mi characters by default (a transport passes <see cref="DeviceTransportRequest.MaxBufferedOutputLength"/> of its request).</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="encoding"/> or <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxQueuedChars"/> is less than 1.</exception>
	public TransportInbox(Encoding encoding, TimeProvider timeProvider, int maxQueuedChars = NetTillerOptions.DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH)
	{
		ArgumentNullException.ThrowIfNull(encoding);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxQueuedChars, 1);

		_decoder = encoding.GetDecoder();
		_timeProvider = timeProvider;
		_maxQueuedChars = maxQueuedChars;
	}

	/// <summary>Gets whether <see cref="Complete"/> has been called.</summary>
	/// <value><see langword="true"/> once no more data will arrive.</value>
	internal bool IsCompleted => Volatile.Read(ref _completedFlag) != 0;

	/// <summary>Gets whether more text was pushed than the inbox may hold, so output was dropped.</summary>
	/// <value><see langword="true"/> once the limit was exceeded; it never becomes <see langword="false"/> again.</value>
	/// <remarks>A transport checks it after <see cref="Push"/> and stops receiving when it is set, because every later byte is discarded.</remarks>
	public bool IsOverflowed => Volatile.Read(ref _overflowFlag) != 0;

	/// <summary>Decodes received bytes and queues the resulting text.</summary>
	/// <param name="data">The bytes just received, in order.</param>
	/// <remarks>Never blocks. Once the inbox has overflowed, the bytes are discarded. Call it from one thread at a time, in the order the bytes were received; a call after <see cref="Complete"/> queues nothing.</remarks>
	public void Push(ReadOnlySpan<byte> data)
	{
		if (data.IsEmpty || IsOverflowed)
		{
			return;
		}

		// The decoder must see every byte, also a chunk that decodes to nothing yet (the lead byte of a multi-byte character): GetCharCount
		// does not change its state, so skipping the decode of such a chunk would drop the byte and turn the rest of the character into U+FFFD.
		int maxChars = _decoder.GetCharCount(data, flush: false);
		char[] rented = ArrayPool<char>.Shared.Rent(Math.Max(maxChars, 1));
		try
		{
			int written = _decoder.GetChars(data, rented, flush: false);
			if (written > 0)
			{
				Enqueue(new string(rented, 0, written));
			}
		}
		finally
		{
			ArrayPool<char>.Shared.Return(rented);
		}
	}

	private void Enqueue(string text)
	{
		if (Interlocked.Add(ref _queuedChars, text.Length) <= _maxQueuedChars)
		{
			// The write fails only when the inbox was completed, possibly by another thread while this call was in progress: text that arrives after the close is discarded.
			_ = _channel.Writer.TryWrite(text);
			return;
		}

		// Text that arrives after the close counts nothing against the limit: it must not turn a clean close into an overflow, which would discard the backlog that was queued before the close.
		if (IsCompleted)
		{
			return;
		}

		// Do not block the caller (see the remarks of the class): remember the overflow and close the channel so that a waiting reader wakes up.
		Volatile.Write(ref _overflowFlag, 1);
		_channel.Writer.TryComplete();
	}

	/// <summary>Marks the inbox closed: text already queued stays readable, then every wait returns <see langword="false"/>.</summary>
	/// <remarks>Safe to call from any thread and more than once. A transport completes the inbox when the connection is lost, aborted or disposed, or, for a remote close, after its last read has been pushed.</remarks>
	public void Complete()
	{
		Volatile.Write(ref _completedFlag, 1);
		_channel.Writer.TryComplete();
	}

	/// <summary>Drains everything queued so far without waiting.</summary>
	/// <returns>The text, or the empty string when nothing is queued.</returns>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when more text was pushed than the inbox may hold (see <see cref="IsOverflowed"/>); <see cref="DeviceOutputLimitExceededException.Limit"/> is the inbox limit.</exception>
	/// <remarks>Belongs to the one consumer of the inbox. After an overflow the queued backlog is discarded and every call throws.</remarks>
	public string ReadAvailable()
	{
		ThrowIfOverflowed();

		if (!_channel.Reader.TryRead(out string? first))
		{
			return string.Empty;
		}

		if (!_channel.Reader.TryRead(out string? second))
		{
			Interlocked.Add(ref _queuedChars, -first.Length);
			return first;
		}

		StringBuilder builder = new StringBuilder(first.Length + second.Length).Append(first).Append(second);
		while (_channel.Reader.TryRead(out string? next))
		{
			builder.Append(next);
		}

		Interlocked.Add(ref _queuedChars, -builder.Length);
		return builder.ToString();
	}

	/// <summary>Waits until text is queued, the timeout elapses, or the inbox is closed and empty.</summary>
	/// <param name="timeout">The maximum time to wait, measured with the configured time provider.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns><see langword="true"/> when text is available; <see langword="false"/> on timeout or when closed and empty.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="timeout"/> is greater than 4,294,967,294 milliseconds (about 49.7 days) and the call has to wait.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// <para>
	/// A <paramref name="timeout"/> of zero or less does not wait: the call returns <see langword="true"/> when text is queued and <see langword="false"/> otherwise. The inbox does not treat
	/// <see cref="Timeout.InfiniteTimeSpan"/> as unbounded, so a transport that must wait without a limit loops over waits of a finite slice.
	/// </para>
	/// <para>An overflowed inbox reports data, so that the caller reads it and learns of the failure from <see cref="ReadAvailable"/>. Belongs to the one consumer of the inbox.</para>
	/// </remarks>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (IsOverflowed || _channel.Reader.TryPeek(out _))
		{
			return true;
		}

		if (_channel.Reader.Completion.IsCompleted || timeout <= TimeSpan.Zero)
		{
			return false;
		}

		using CancellationTokenSource timeoutSource = new(timeout, _timeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
		try
		{
			return await _channel.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false) || IsOverflowed;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return IsOverflowed;
		}
	}

	private void ThrowIfOverflowed()
	{
		if (!IsOverflowed)
		{
			return;
		}

		// Free the backlog: the consumer is the only reader, and it will not use this text (the output after it is gone).
		while (_channel.Reader.TryRead(out _))
		{
		}

		Volatile.Write(ref _queuedChars, 0);
		throw new DeviceOutputLimitExceededException(
			$"The device sent more output than the session can buffer ({_maxQueuedChars} characters) while it was not being read. The output was discarded and the session cannot be used any more.")
		{
			Limit = _maxQueuedChars,
		};
	}
}
