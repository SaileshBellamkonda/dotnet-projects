// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// The bytes of a session over channels that take each other's place. It keeps what it sent, so that a new channel can
/// send again what the peer did not read, and counts what was read from it, so that the peer can do the same.
/// </summary>
/// <remarks>
/// <para>
/// A write takes data until 32 KiB are unsent and then waits. A read waits while no channel is attached. One reader and
/// one writer can use it at the same time. Both sides of a resumable session use it; a caller of the libraries gets it
/// as the stream of a session and does not make one.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.2.
/// </para>
/// </remarks>
public sealed class SshResumeStream : Stream
{
	private const int CHUNK = 32 * 1024;

	private readonly Lock _gate = new();
	private readonly int _replay;

	// The bytes from the oldest one that can be sent again to the newest one taken, at their position modulo the length.
	private byte[]? _ring;
	private ulong _taken;
	private ulong _sent;
	private ulong _given;
	private ulong _read;
	private Attachment? _attached;
	private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private Exception? _failure;
	private bool _writesComplete;
	private bool _finished;

	// What reads fail with once everything of a session that ended with a failure was read.
	private Exception? _ending;
	private bool _peerEnded;

	/// <summary>Initializes a new instance of the <see cref="SshResumeStream"/> class.</summary>
	/// <param name="replaySize">How many sent bytes are kept, which is also the window of its channels.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the size is not positive.</exception>
	public SshResumeStream(int replaySize)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replaySize);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(replaySize, Array.MaxLength - CHUNK);
		_replay = replaySize;
	}

	/// <summary>Gets how many bytes were read from the channels and passed on.</summary>
	/// <value>The count over the whole life of the session. It is exact once <see cref="Detach"/> has returned.</value>
	public ulong BytesRead
	{
		get
		{
			lock (_gate)
			{
				return _read;
			}
		}
	}

	/// <inheritdoc/>
	public override bool CanRead => true;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => true;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <summary>Tells whether everything from a count of the peer on can be sent again.</summary>
	/// <param name="peerCount">How many bytes the peer says it has read.</param>
	/// <returns>
	/// <see langword="false"/> when the count is above what was given to a channel, or more than the replay size below
	/// what was completely sent.
	/// </returns>
	public bool CanServe(ulong peerCount)
	{
		lock (_gate)
		{
			return peerCount <= _given && (_sent <= (ulong)_replay || peerCount >= _sent - (ulong)_replay);
		}
	}

	/// <summary>Uses a channel from now on: sends from the count of the peer and reads what it brings.</summary>
	/// <param name="channel">A new channel of the session.</param>
	/// <param name="peerCount">How many bytes the peer says it has read.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="channel"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the count cannot be served.</exception>
	public void Attach(ISshChannel channel, ulong peerCount)
	{
		ArgumentNullException.ThrowIfNull(channel);
		Attachment next = new(channel, peerCount);

		lock (_gate)
		{
			if (!CanServe(peerCount))
			{
				throw new ArgumentOutOfRangeException(nameof(peerCount), "The count of the peer cannot be served.");
			}

			_attached?.Stop();
			_attached = next;
			_sent = Math.Max(_sent, peerCount);
			Signal();
		}

		_ = Task.Run(() => SendAsync(next), CancellationToken.None);
	}

	/// <summary>Stops using the attached channel, without closing it.</summary>
	/// <returns><see cref="BytesRead"/>, which stays as it is until a channel is attached again.</returns>
	public ulong Detach()
	{
		lock (_gate)
		{
			_attached?.Stop();
			_attached = null;
			Signal();

			return _read;
		}
	}

	/// <summary>Says that no more is written: each channel gets the end of file after the data.</summary>
	public void CompleteWrites()
	{
		lock (_gate)
		{
			_writesComplete = true;
			Signal();
		}
	}

	/// <summary>Waits until a channel has taken everything written, and the end of file if there is one.</summary>
	/// <param name="channel">The attached channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that also completes when the channel is no longer the attached one.</returns>
	public async ValueTask WaitSentAsync(ISshChannel channel, CancellationToken cancellationToken = default)
	{
		while (true)
		{
			Task changed;

			lock (_gate)
			{
				if (_attached is not { } attached || attached.Channel != channel || attached.Unsendable || _failure is not null
					|| (attached.Cursor >= _taken && (!_writesComplete || attached.EndSent)))
				{
					return;
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Says that the session ended: what its last channel still brings is read, and nothing is written.</summary>
	/// <param name="ending">
	/// What reads fail with after that, or <see langword="null"/> when the session ended in order and they then see the end
	/// of the data.
	/// </param>
	public void Finish(Exception? ending = null)
	{
		lock (_gate)
		{
			_ending ??= ending;
			_finished = true;
			Signal();
		}
	}

	/// <summary>Says that the session is over: pending and later reads and writes fail.</summary>
	/// <param name="failure">What they fail with.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="failure"/> is <see langword="null"/>.</exception>
	public void Fail(Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		lock (_gate)
		{
			_failure ??= failure;
			_attached?.Stop();
			_attached = null;
			_ring = null;
			Signal();
		}
	}

	/// <inheritdoc/>
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (true)
		{
			Attachment? attached;
			Task changed;

			lock (_gate)
			{
				ThrowIfFailed();

				if (_peerEnded)
				{
					return 0;
				}

				if (_finished && _attached is not { Broken: false })
				{
					return _ending is null ? 0 : throw _ending;
				}

				attached = _attached;
				changed = _changed.Task;
			}

			if (attached is null || attached.Broken)
			{
				await changed.WaitAsync(cancellationToken).ConfigureAwait(false);

				continue;
			}

			int count;

			try
			{
				using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(attached.Token, cancellationToken);
				count = await attached.Channel.Stream.ReadAsync(buffer, either.Token).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested
				&& exception is OperationCanceledException or SshException or ObjectDisposedException or IOException)
			{
				// The channel is gone or was taken out of use; the next one brings again what this one did not.
				lock (_gate)
				{
					attached.Broken = true;
				}

				continue;
			}

			lock (_gate)
			{
				// What a channel no longer attached brings was not counted by the peer, which sends it again.
				if (_attached != attached)
				{
					continue;
				}

				if (count == 0 && buffer.Length > 0)
				{
					_peerEnded = true;
				}

				_read += (ulong)count;

				return count;
			}
		}
	}

	/// <inheritdoc/>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) =>
		ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

	/// <inheritdoc/>
	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (!buffer.IsEmpty)
		{
			Task changed;

			lock (_gate)
			{
				ThrowIfFailed();

				if (_finished)
				{
					throw new SshException("The session has ended.");
				}

				if (_writesComplete)
				{
					throw new InvalidOperationException("The writing side of the session is complete.");
				}

				int room = CHUNK - (int)(_taken - _sent);

				if (room > 0)
				{
					int count = Math.Min(room, buffer.Length);
					Keep(buffer.Span[..count]);
					buffer = buffer[count..];
					Signal();

					continue;
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) =>
		WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

	/// <inheritdoc/>
	public override void Flush()
	{
		// Written data is on its way as soon as a channel takes it.
	}

	/// <inheritdoc/>
	public override Task FlushAsync(CancellationToken cancellationToken) =>
		cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Fail(new ObjectDisposedException(nameof(SshResumeStream)));
		}

		base.Dispose(disposing);
	}

	// The caller holds the lock. At most CHUNK bytes are ahead of what was sent, so nothing that can still be asked for
	// is written over.
	private void Keep(ReadOnlySpan<byte> data)
	{
		_ring ??= new byte[_replay + CHUNK];
		int at = (int)(_taken % (ulong)_ring.Length);
		int first = Math.Min(data.Length, _ring.Length - at);
		data[..first].CopyTo(_ring.AsSpan(at));
		data[first..].CopyTo(_ring);
		_taken += (ulong)data.Length;
	}

	// The caller holds the lock.
	private int Copy(ulong from, byte[] piece)
	{
		int count = (int)Math.Min((ulong)piece.Length, _taken - from);
		int at = (int)(from % (ulong)_ring!.Length);
		int first = Math.Min(count, _ring.Length - at);
		_ring.AsSpan(at, first).CopyTo(piece);
		_ring.AsSpan(0, count - first).CopyTo(piece.AsSpan(first));

		return count;
	}

	private void Signal()
	{
		TaskCompletionSource changed = _changed;
		_changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		changed.TrySetResult();
	}

	private void ThrowIfFailed()
	{
		if (_failure is not null)
		{
			throw _failure;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that takes nothing more is replaced by the next one.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "The reading side learns why.")]
	private async Task SendAsync(Attachment attached)
	{
		byte[] piece = new byte[CHUNK];

		try
		{
			while (true)
			{
				int count = 0;
				bool end = false;
				Task changed;

				lock (_gate)
				{
					if (_attached != attached)
					{
						return;
					}

					changed = _changed.Task;

					if (attached.Cursor < _taken)
					{
						count = Copy(attached.Cursor, piece);
						_given = Math.Max(_given, attached.Cursor + (ulong)count);
					}
					else
					{
						end = _writesComplete && !attached.EndSent;
					}
				}

				if (count > 0)
				{
					await attached.Channel.Stream.WriteAsync(piece.AsMemory(0, count), attached.Token).ConfigureAwait(false);

					lock (_gate)
					{
						if (_attached != attached)
						{
							return;
						}

						attached.Cursor += (ulong)count;
						_sent = Math.Max(_sent, attached.Cursor);
						Signal();
					}
				}
				else if (end)
				{
					await attached.Channel.CompleteWritesAsync(attached.Token).ConfigureAwait(false);

					lock (_gate)
					{
						attached.EndSent = true;
						Signal();
					}
				}
				else
				{
					await changed.WaitAsync(attached.Token).ConfigureAwait(false);
				}
			}
		}
		catch (Exception)
		{
			// The channel closed, its connection was lost, or it was taken out of use.
			lock (_gate)
			{
				attached.Unsendable = true;
				Signal();
			}
		}
	}

	// One channel in use. The lock of the stream guards what changes.
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The source has no timer and no wait handle.")]
	private sealed class Attachment(ISshChannel channel, ulong cursor)
	{
		private readonly CancellationTokenSource _stopped = new();

		public ISshChannel Channel => channel;

		public CancellationToken Token => _stopped.Token;

		public ulong Cursor { get; set; } = cursor;

		public bool EndSent { get; set; }

		/// <summary>Gets or sets a value indicating whether nothing more can be read from the channel.</summary>
		public bool Broken { get; set; }

		/// <summary>Gets or sets a value indicating whether nothing more can be sent on the channel.</summary>
		public bool Unsendable { get; set; }

		// On another thread than the caller's, which holds the lock.
		public void Stop() => _ = _stopped.CancelAsync();
	}
}
