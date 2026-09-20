// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport that passes everything through to the transport it wraps and records the conversation as a transcript, with every secret of the connection masked at the moment it is recorded.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is recorded.</b> The text written to the device and the text read from it, each as an entry stamped with the time since the recorder was made (read from the <see cref="TimeProvider"/> it was given, so a fake clock stamps the entries), and the
/// close of the transport. The caller of the transport always gets the real text: only the copy that goes to the transcript is masked. A transcript that is a <see cref="FileSessionTranscriptSink"/> transcript is a file that <see cref="TranscriptReader"/> reads back.
/// </para>
/// <para>
/// <b>Masking at record time.</b> A write is masked whole. A read arrives in pieces that end where the device chose to end them, so the reads go through a <see cref="SecretMaskStream"/>: the end of a piece that could still be the beginning of a secret is held until the
/// next piece, a secret that two reads cut in two is recorded masked whole, and what is still held when the transport is disposed is recorded as the mask. The rule is the one of <see cref="SecretMasker"/>, which is also the rule of the session transcript.
/// </para>
/// <para>
/// <b>Refusal.</b> A text in which a secret would survive the masking is not written: a secret that is the mask itself, or a run of its character, is put back by the masking and cannot be hidden. The write or the read that carries it fails with a
/// <see cref="DeviceUnsupportedException"/> whose message is fixed and never quotes a secret; nothing of the text reaches the transcript, a write is not sent, and a read gives the caller no text. The held end of a read that is refused at the close is dropped.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="ReadAvailable"/> is synchronous and only queues the entry. The queue is written to the transcript by the asynchronous members (<see cref="WriteAsync"/>, <see cref="WaitForDataAsync"/> and <see cref="DisposeAsync"/>), which the session
/// calls all the time, so the transcript follows the session closely and is complete when the transport is disposed. Like the transports it wraps, the recorder is driven by one reader and one writer at a time.
/// </para>
/// <para>
/// <b>What it forwards.</b> <see cref="Abort"/> reaches the wrapped transport when that one can be aborted and does nothing when it cannot, as the session treats a transport that cannot be aborted; <see cref="ConnectionDetails"/> are the ones the wrapped transport
/// learned, or empty ones when it has none, which is what a probe reads from a transport that offers none. Disposing the recorder disposes the transcript and the wrapped transport.
/// </para>
/// <para>
/// <b>What it hides.</b> The recorder offers the transport, abort and connection-details interfaces and no other. A capability that a protocol package reaches through an interface of its own transport (the SSH package asks the transport of a session for its connection, which carries
/// the exec and SFTP channels of file transfer) is not offered by a recorded transport, so what is recorded is the interactive conversation of the session and the session has no such capability while it is recorded.
/// </para>
/// <para>
/// <b>Limits of the masking.</b> Only the secrets that the masker was given are masked, so the enable secret of a credential that belongs to one target, which is neither on the request nor in the options, is recorded as it was typed. A secret of fewer than three characters is never masked and a
/// secret of three to seven characters inside a longer word is not recognised as a secret there, so the refusal fires only for a secret that survives in a form the masker recognises. Because the recorder holds back the end of a read that could begin a secret and the entries are written by the asynchronous members, a recording that is read while the transport is in use can lack the most recent entries.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// ISessionTranscript transcript = await sink.OpenAsync(new TranscriptSessionInfo { SessionId = Guid.CreateVersion7(), DeviceType = "linux" });
/// await using RecordingTransport recorder = new(transport, new SecretMasker([password, enableSecret]), transcript, TimeProvider.System);
/// </code>
/// </example>
public sealed class RecordingTransport : IDeviceTransport, IAbortableTransport, IDeviceConnectionDetailsSource
{
	private const string REFUSED = "The recording was refused: a secret of the connection would have been written to it.";

	private readonly IDeviceTransport _inner;

	private readonly SecretMasker _masker;

	private readonly ISessionTranscript _transcript;

	private readonly TimeProvider _timeProvider;

	private readonly long _start;

	private readonly SecretMaskStream _reads;

	private readonly Lock _gate = new();

	private readonly Queue<TranscriptEntry> _pending = new();

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A flush that still waits for the gate must find it usable after the transport was disposed; a semaphore whose wait handle nobody asked for holds no unmanaged resource.")]
	private readonly SemaphoreSlim _flushGate = new(1, 1);

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="RecordingTransport"/> class.</summary>
	/// <param name="inner">The transport to wrap. The recorder disposes it when it is disposed.</param>
	/// <param name="masker">The masker that holds the secrets of the connection. Everything that is recorded is masked with it.</param>
	/// <param name="transcript">The transcript that receives the entries. The recorder disposes it when it is disposed.</param>
	/// <param name="timeProvider">The clock that stamps the entries: each entry carries the time since this constructor ran.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/>, <paramref name="masker"/>, <paramref name="transcript"/> or <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	public RecordingTransport(IDeviceTransport inner, SecretMasker masker, ISessionTranscript transcript, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentNullException.ThrowIfNull(masker);
		ArgumentNullException.ThrowIfNull(transcript);
		ArgumentNullException.ThrowIfNull(timeProvider);

		_inner = inner;
		_masker = masker;
		_transcript = transcript;
		_timeProvider = timeProvider;
		_start = timeProvider.GetTimestamp();
		_reads = masker.OpenStream();
	}

	/// <inheritdoc/>
	public bool IsAlive => _inner.IsAlive;

	/// <summary>Gets what the wrapped transport learned about the device while it connected.</summary>
	/// <value>The details of the wrapped transport when it offers them; otherwise details with no member set.</value>
	public DeviceConnectionDetails ConnectionDetails => _inner is IDeviceConnectionDetailsSource source ? source.ConnectionDetails : new DeviceConnectionDetails();

	/// <summary>Starts tearing the connection of the wrapped transport down and returns at once.</summary>
	/// <remarks>Does nothing when the wrapped transport cannot be aborted. Nothing is recorded.</remarks>
	public void Abort() => (_inner as IAbortableTransport)?.Abort();

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">A secret would survive the masking of <paramref name="data"/>; nothing was sent or recorded, and the message is fixed.</exception>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);

		string masked = _masker.Mask(data);
		Refuse(masked);
		await _inner.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		Queue(TranscriptDirection.Write, masked);

		// The text was sent, so it is recorded whatever the token does now: a cancellation must not report a write that happened as one that did not.
		await FlushAsync(CancellationToken.None).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">A secret would survive the masking of what was read; nothing of it was recorded and the message is fixed.</exception>
	public string ReadAvailable()
	{
		string text = _inner.ReadAvailable();
		if (text.Length > 0)
		{
			lock (_gate)
			{
				string released = _reads.Push(text);

				// A short secret at the end of a piece that runs into held text is part of a longer word there, so a letter stands for what follows. Not next to a mask: its asterisks can spell a secret.
				bool runsOn = _reads.HasHeldText && !released.AsSpan(Math.Max(0, released.Length - SecretMasker.MASK.Length)).Contains('*');
				Refuse(runsOn ? released + "a" : released);
				Queue(TranscriptDirection.Read, released);
			}
		}

		return text;
	}

	/// <inheritdoc/>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		await FlushAsync(cancellationToken).ConfigureAwait(false);
		return await _inner.WaitForDataAsync(timeout, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Records the held end of the last read, masked, and the close; writes what is queued; and disposes the transcript and the wrapped transport, whatever happens. A failure of the transcript reaches the caller after the wrapped transport was disposed. A
	/// second call does nothing.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 1)
		{
			return;
		}

		try
		{
			lock (_gate)
			{
				string held = _reads.Complete();
				if (held.Length > 0 && !_masker.ContainsSecret(held))
				{
					Queue(TranscriptDirection.Read, held);
				}

				Queue(TranscriptDirection.Close, null);
			}

			await FlushAsync(CancellationToken.None).ConfigureAwait(false);
		}
		finally
		{
			try
			{
				await _transcript.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				await _inner.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private void Refuse(string masked)
	{
		if (_masker.ContainsSecret(masked))
		{
			throw new DeviceUnsupportedException(REFUSED);
		}
	}

	// A read queues its entry while it holds the gate for the mask stream; System.Threading.Lock can be entered again by the thread that holds it, so the queue takes the gate itself and a write needs no other lock.
	private void Queue(TranscriptDirection direction, string? text)
	{
		if (direction != TranscriptDirection.Close && string.IsNullOrEmpty(text))
		{
			return;
		}

		TranscriptEntry entry = new(_timeProvider.GetElapsedTime(_start), direction, text);
		lock (_gate)
		{
			_pending.Enqueue(entry);
		}
	}

	private async ValueTask FlushAsync(CancellationToken cancellationToken)
	{
		await _flushGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			while (true)
			{
				TranscriptEntry entry;
				lock (_gate)
				{
					if (!_pending.TryPeek(out entry))
					{
						return;
					}
				}

				await _transcript.AppendAsync(entry, cancellationToken).ConfigureAwait(false);
				lock (_gate)
				{
					_ = _pending.Dequeue();
				}
			}
		}
		finally
		{
			_ = _flushGate.Release();
		}
	}
}
