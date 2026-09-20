// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport that answers a session from a recording of an earlier session instead of a device, on the manual clock of the test.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it replays.</b> The recording is a transcript of a command-line session (<see cref="TranscriptKind.Cli"/>), read with <see cref="TranscriptReader"/> or made in memory. Its writes say what the session writes, its reads what the device answers. A read that stands before the first write
/// is the device speaking first (a banner and a prompt) and is readable as soon as the clock reaches its offset. A read that follows a write is readable once the session has written that write, a delay of the recorded distance (the offset of the read minus the offset of the write) after it.
/// <see cref="ReplayMode"/> says what counts as having written it. The close and the error entries of a recording mark the end of the recording and change nothing on the channel: a recorded close is the close of the session that was recorded, not a device that hung up, so a device that hangs up is added
/// with <see cref="Close"/>.
/// </para>
/// <para>
/// <b>The clock.</b> The transport never sleeps. <see cref="WaitForDataAsync"/> moves the manual clock forward to the next read that is due, never past it, and returns <see langword="true"/>; when no read is due within the timeout it moves the clock by the timeout and returns
/// <see langword="false"/>. A wait that nothing ends (a session that waits for a read that the recording never delivers) trips a fuse when the clock has run more than six hours past the creation of the transport, with an <see cref="InvalidOperationException"/>, instead of hanging the test.
/// </para>
/// <para>
/// <b>A mismatch.</b> A write that the recording does not expect throws a <see cref="ReplayMismatchException"/> whose message is a secret-free diff. The mismatch is final: every later write throws the same exception, and what was readable before stays readable.
/// </para>
/// <para>
/// <b>Secrets.</b> Every write of the session is masked with the masker of the connection, as a call on its own, before it is compared, listed or shown in a diff; the recorded text is masked with the same masker. A secret that the session writes in two calls is therefore masked in neither
/// (the recorder masks each write on its own too), is not the mask that the recording holds, and is a mismatch.
/// </para>
/// <para>
/// <b>The device side.</b> <see cref="Emit"/>, <see cref="EmitAfter"/> and <see cref="Close"/> add what the recording does not carry: text the device sends of its own accord and a device that hangs up. <see cref="Writes"/> lists what the session wrote, masked. The text that is readable is bounded
/// by the limit of the connection, as it is for the transports of the protocol packages: more unread text than the limit fails <see cref="ReadAvailable"/> with <see cref="DeviceOutputLimitExceededException"/>.
/// </para>
/// <para>
/// <b>Threads.</b> The transport is driven by one session at a time, one operation at a time, as a session drives its transport. Only <see cref="DisposeAsync"/> may be called from several threads at once.
/// </para>
/// </remarks>
public sealed class ReplayTransport : IDeviceTransport
{
	private const int DEFAULT_MAX_BUFFERED_CHARS = 16 * 1024 * 1024;

	private const string FUSE_MESSAGE = "Fake time ran past the fuse limit: a wait loop in the code under test is not terminating.";

	private const string CLOSED_MESSAGE = "The replayed device closed the channel.";

	private static readonly TimeSpan _fuse = TimeSpan.FromHours(6);

	private static readonly TimeSpan _unlimitedWait = TimeSpan.FromHours(1);

	private readonly ManualTimeProvider _time;

	private readonly TimeSpan _fuseDeadline;

	private readonly SecretMasker _masker;

	private readonly IReplayMatcher _matcher;

	private readonly TransportInbox _inbox;

	private readonly PriorityQueue<string, (TimeSpan Due, long Sequence)> _scheduled = new();

	private readonly List<string> _writes = [];

	private readonly List<ReplayEvent> _released = [];

	private ReplayMismatchException? _mismatch;

	private long _sequence;

	private volatile bool _closed;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="ReplayTransport"/> class.</summary>
	/// <param name="recording">The recording to replay.</param>
	/// <param name="mode">How strictly the session has to repeat what the recording says it wrote.</param>
	/// <param name="time">The manual clock that the transport advances while a session waits; the fuse counts from its time when this constructor runs.</param>
	/// <param name="masker">The masker that holds the secrets of the connection: the texts of the recording and of the session are masked with it before they are compared, and before they appear in a diff.</param>
	/// <param name="maxBufferedChars">The most characters that may be readable and not read; the default is the default limit of the connection, 16 Mi characters.</param>
	/// <exception cref="ArgumentNullException"><paramref name="recording"/>, <paramref name="time"/> or <paramref name="masker"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="ReplayMode"/>, or <paramref name="maxBufferedChars"/> is less than 1.</exception>
	/// <exception cref="InvalidDataException">The recording cannot be replayed (it is not a command-line session, it is empty, it ended at its size limit, it holds a text that was cut, it holds entries after its close, it holds an entry whose time is negative or beyond the first 24 hours of the session, or, in fuzzy mode, a recorded line is not a regular expression); the message is fixed and quotes nothing of the recording.</exception>
	public ReplayTransport(SessionRecording recording, ReplayMode mode, ManualTimeProvider time, SecretMasker masker, int maxBufferedChars = DEFAULT_MAX_BUFFERED_CHARS)
	{
		ArgumentNullException.ThrowIfNull(recording);
		ArgumentNullException.ThrowIfNull(time);
		ArgumentNullException.ThrowIfNull(masker);
		ReplayRecordings.RequireMode(mode);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxBufferedChars, 1);

		ReplayScript script = ReplayScript.Compile(recording, mode, masker);
		_time = time;
		_fuseDeadline = time.Elapsed + _fuse;
		_masker = masker;
		_matcher = script.CreateMatcher(masker);
		_inbox = new TransportInbox(Encoding.UTF8, time, maxBufferedChars);

		foreach (ReplayEvent read in script.Leading)
		{
			Schedule(time.Elapsed + read.Delay, read.Text);
		}
	}

	/// <inheritdoc/>
	public bool IsAlive => !_closed && Volatile.Read(ref _disposed) == 0 && !_inbox.IsOverflowed;

	/// <summary>Gets the texts that the session wrote, masked, in the order they were accepted.</summary>
	/// <value>One entry for each accepted write that was not empty; a write that was refused with a mismatch is not listed.</value>
	public IReadOnlyList<string> Writes => _writes;

	/// <summary>Makes text readable now, as a device that sends it of its own accord.</summary>
	/// <param name="text">The text; empty text sends nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>Text that is sent after <see cref="Close"/> or after the transport was disposed is dropped.</remarks>
	public void Emit(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length == 0 || !Receives)
		{
			return;
		}

		ReleaseDue();
		Push(text);
	}

	/// <summary>Makes text readable after a delay of the manual clock, as a device that sends it of its own accord.</summary>
	/// <param name="delay">The delay, counted from the time of this call.</param>
	/// <param name="text">The text; empty text sends nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="delay"/> is negative.</exception>
	/// <remarks>Text that is sent after <see cref="Close"/> or after the transport was disposed is dropped.</remarks>
	public void EmitAfter(TimeSpan delay, string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);

		if (text.Length == 0 || !Receives)
		{
			return;
		}

		Schedule(_time.Elapsed + delay, text);
	}

	/// <summary>Closes the channel from the device side: the text that is readable stays readable, the text that was still to arrive never arrives, and a write fails.</summary>
	/// <remarks>Safe to call more than once.</remarks>
	public void Close()
	{
		ReleaseDue();
		_scheduled.Clear();
		_closed = true;
		_inbox.Complete();
	}

	/// <inheritdoc/>
	/// <exception cref="ReplayMismatchException">The text is not what the recording expects at this point (or a mismatch happened before); nothing was accepted.</exception>
	/// <exception cref="DeviceConnectionException">The device closed the channel (<see cref="Close"/>).</exception>
	/// <exception cref="ObjectDisposedException">The transport was disposed.</exception>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

		if (_closed)
		{
			throw new DeviceConnectionException(CLOSED_MESSAGE);
		}

		if (_mismatch is not null)
		{
			throw _mismatch;
		}

		if (data.Length == 0)
		{
			return ValueTask.CompletedTask;
		}

		string masked = _masker.Mask(data);
		_released.Clear();
		try
		{
			_matcher.Accept(masked, _writes.Count, _released);
		}
		catch (ReplayMismatchException mismatch)
		{
			_mismatch = mismatch;
			throw;
		}

		_writes.Add(masked);
		TimeSpan now = _time.Elapsed;
		foreach (ReplayEvent read in _released)
		{
			Schedule(now + read.Delay, read.Text);
		}

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceOutputLimitExceededException">More text was readable than the limit allows; the text was discarded and the message holds none of it.</exception>
	public string ReadAvailable()
	{
		ReleaseDue();
		return _inbox.ReadAvailable();
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The clock ran more than six hours past the creation of the transport.</exception>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		ReleaseDue();
		if (await _inbox.WaitForDataAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
		{
			return true;
		}

		if (!IsAlive)
		{
			return false;
		}

		TimeSpan wait = timeout < TimeSpan.Zero ? _unlimitedWait : timeout;
		if (_scheduled.TryPeek(out _, out (TimeSpan Due, long Sequence) next) && next.Due - _time.Elapsed <= wait)
		{
			Advance(next.Due - _time.Elapsed);
			ReleaseDue();
			return await _inbox.WaitForDataAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
		}

		Advance(wait);
		return false;
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			_inbox.Complete();
		}

		return ValueTask.CompletedTask;
	}

	private bool Receives => !_closed && Volatile.Read(ref _disposed) == 0;

	private void Schedule(TimeSpan due, string text) => _scheduled.Enqueue(text, (due, _sequence++));

	// Moves the reads that are due into the inbox, in the order of their due times and then of the calls that scheduled them.
	private void ReleaseDue()
	{
		TimeSpan now = _time.Elapsed;
		while (_scheduled.TryPeek(out string? text, out (TimeSpan Due, long Sequence) next) && next.Due <= now)
		{
			_ = _scheduled.Dequeue();
			Push(text);
		}
	}

	private void Push(string text) => _inbox.Push(Encoding.UTF8.GetBytes(text));

	private void Advance(TimeSpan by)
	{
		_time.Advance(by);
		if (_time.Elapsed > _fuseDeadline)
		{
			throw new InvalidOperationException(FUSE_MESSAGE);
		}
	}
}
