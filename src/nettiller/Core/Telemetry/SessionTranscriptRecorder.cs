// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The side of a session that writes its transcript: it masks the secrets of the session in everything it records, holds back what could still become a secret, and keeps the transcript honest about failures.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is recorded.</b> Everything the session reads (as the engine delivers it, after line feeds are normalized and escape sequences are removed), the writes of the session when it records writes, and
/// two state events: the failure of an operation or of the opening, and the close. What the session writes while it closes (leaving a mode, the logout) is recorded even when writes are not, because the end
/// of a session is the part of the record that an audit looks for. A secret the session types is recorded as the mask and the line end, whatever the length of the secret.
/// </para>
/// <para>
/// <b>Secrets.</b> The text goes through the <see cref="SecretSet"/> of the session before the sink sees it, so no sink ever holds a credential. A read ends where the device chose to end it, and a secret can be
/// cut by that: the end of each read that could still be the start of a secret is held back and released with the next read, masked if the secret turns out to be complete. What the close finds held back is
/// masked whole. Writes are complete texts and are not held.
/// </para>
/// <para>
/// <b>Failures.</b> A transcript is a record, so a session does not go on without one. A sink that throws, or that says through <see cref="ISessionTranscriptFaults"/> that it stopped, fails the session once
/// with a <see cref="NetTillerException"/> whose message is fixed text (it names neither the store nor the cause; the cause is logged as a bounded type name). A failure that is found while the session closes is
/// only logged, because a close never throws and the logout must still be sent.
/// </para>
/// <para>
/// <b>Time bound.</b> A sink that does not answer an entry within <see cref="DeviceConnectionOptions.SessionCloseTimeout"/> has failed like one that threw: the session ends once with the same fixed message, nothing more is
/// sent to the sink, and the entry that was left behind is not waited for any more. The caller's own cancellation is not used for this, because the entries a session writes while it is being cancelled are recorded on purpose.
/// Only the calls that hold the gate are bounded, which bounds the callers that wait for it too: each of them ends within one time bound of the call before it. Closing the transcript of the sink is bounded by the session that owns the recorder.
/// </para>
/// <para>
/// One gate serializes the calls, so a read and the close of the session cannot interleave their entries.
/// </para>
/// </remarks>
internal sealed class SessionTranscriptRecorder : IAsyncDisposable
{
	/// <summary>The message of the failure that a transcript that cannot be kept causes. It is fixed text: no path, no cause, no secret.</summary>
	internal const string FAILURE_MESSAGE = "The session transcript could not be kept, so the session was ended. A transcript is a record and a session does not go on without it.";

	private static readonly TimeSpan _maxLimit = TimeSpan.FromMilliseconds(int.MaxValue);

	private readonly ISessionTranscript _transcript;

	private readonly SecretSet _secrets;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	private readonly Guid _sessionId;

	private readonly bool _recordWrites;

	private readonly long _start;

	private readonly TimeSpan _limit;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call that still waits for the gate must find it usable after the recorder was closed; a semaphore whose wait handle nobody asked for holds no unmanaged resource.")]
	private readonly SemaphoreSlim _gate = new(1, 1);

	private readonly SecretMaskStream _stream;

	private Func<SecretMasker>? _callSecrets;

	private Exception? _lastError;

	private bool _final;

	private bool _failed;

	private bool _failureRaised;

	private bool _stopped;

	private bool _closed;

	private SessionTranscriptRecorder(ISessionTranscript transcript, SecretSet secrets, TimeProvider timeProvider, ILogger logger, Guid sessionId, bool recordWrites, TimeSpan limit)
	{
		_transcript = transcript;
		_secrets = secrets;
		_stream = new SecretMaskStream(secrets);
		_timeProvider = timeProvider;
		_logger = logger;
		_sessionId = sessionId;
		_recordWrites = recordWrites;
		_limit = limit;
		_start = timeProvider.GetTimestamp();
	}

	/// <summary>Gets the time since the transcript was opened.</summary>
	internal TimeSpan Elapsed => _timeProvider.GetElapsedTime(_start);

	/// <summary>Gets whether the transcript could not be kept.</summary>
	internal bool HasFailed => Volatile.Read(ref _failed);

	/// <summary>Gets the identifier of the session this recorder writes.</summary>
	/// <value>The identifier the transcript was opened with.</value>
	internal Guid SessionId => _sessionId;

	/// <summary>Opens the transcript of a session, when its options ask for one.</summary>
	/// <param name="options">The connection options: the sink or the writer, whether writes are recorded, the identifier of the session, the clock and the logger.</param>
	/// <param name="secrets">The secrets of the session, which are masked in everything that is recorded.</param>
	/// <param name="cancellationToken">A token to observe while the sink opens the transcript.</param>
	/// <returns>The recorder, or <see langword="null"/> when the session has no transcript.</returns>
	/// <exception cref="ArgumentException">Both <see cref="DeviceConnectionOptions.TranscriptWriter"/> and <see cref="DeviceConnectionOptions.TranscriptSink"/> are set.</exception>
	/// <exception cref="NetTillerException">The sink could not open the transcript; the message is fixed text.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a sink throws when it opens is reported as the fixed failure of the transcript; its text is not passed on.")]
	internal static async ValueTask<SessionTranscriptRecorder?> OpenAsync(DeviceConnectionOptions options, SecretSet secrets, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(secrets);

		ISessionTranscriptSink? sink = options.TranscriptSink;
		if (options.TranscriptWriter is { } writer)
		{
			if (sink is not null)
			{
				throw new ArgumentException("Set either TranscriptWriter or TranscriptSink, not both.", nameof(options));
			}

			sink = new TextWriterSessionTranscriptSink(writer, options.DisposeTranscriptWriter);
		}

		if (sink is null)
		{
			return null;
		}

		TimeProvider timeProvider = options.TimeProvider ?? TimeProvider.System;
		ILogger logger = options.Logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
		Guid sessionId = options.SessionId ?? Guid.CreateVersion7(timeProvider.GetUtcNow());
		TranscriptSessionInfo session = new() { SessionId = sessionId, DeviceType = options.DeviceType.Trim() };

		SessionTranscriptRecorder recorder = await OpenAsync(sink, session, secrets, timeProvider, logger, options.TranscriptRecordsWrites, options.SessionCloseTimeout, cancellationToken).ConfigureAwait(false);
		recorder._callSecrets = options.FailureSecrets;
		return recorder;
	}

	/// <summary>Opens a transcript in a sink.</summary>
	/// <param name="sink">The sink.</param>
	/// <param name="session">What the transcript is of.</param>
	/// <param name="secrets">The secrets, which are masked in everything that is recorded.</param>
	/// <param name="timeProvider">The clock.</param>
	/// <param name="logger">The logger.</param>
	/// <param name="recordWrites">Whether writes are recorded.</param>
	/// <param name="closeTimeout">The close timeout that bounds each entry.</param>
	/// <param name="cancellationToken">A token to observe while the sink opens the transcript.</param>
	/// <returns>The recorder.</returns>
	/// <exception cref="NetTillerException">The sink could not open the transcript; the message is fixed text.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a sink throws when it opens is reported as the fixed failure of the transcript; its text is not passed on.")]
	internal static async ValueTask<SessionTranscriptRecorder> OpenAsync(
		ISessionTranscriptSink sink,
		TranscriptSessionInfo session,
		SecretSet secrets,
		TimeProvider timeProvider,
		ILogger logger,
		bool recordWrites,
		TimeSpan closeTimeout,
		CancellationToken cancellationToken)
	{
		ISessionTranscript transcript;
		try
		{
			transcript = await sink.OpenAsync(session, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
		{
			TelemetryLog.TranscriptUnavailable(logger, session.SessionId, TranscriptFailureCause.Open, DeviceExceptionSanitizer.Describe(ex).ExceptionType);
			throw new NetTillerException(FAILURE_MESSAGE) { DeviceStateImpact = DeviceStateImpact.None };
		}

		return new SessionTranscriptRecorder(transcript, secrets, timeProvider, logger, session.SessionId, recordWrites, LimitOf(closeTimeout));
	}

	/// <summary>Records a typed message of an operation; the secrets are masked in its text once more. It does not throw: <see cref="HasFailed"/> says that the transcript could not be kept.</summary>
	/// <param name="entry">The entry, whose text is already redacted.</param>
	/// <returns>A task that completes when the sink accepted the entry or failed.</returns>
	internal async ValueTask MessageAsync(TranscriptEntry entry)
	{
		await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			if (!_stopped)
			{
				await AppendLockedAsync(entry with { Text = _secrets.Scrub(entry.Text) }).ConfigureAwait(false);
			}
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <summary>Marks the end of the session: what is written from now on is recorded even when writes are not, and a failure of the transcript is only logged.</summary>
	internal void BeginFinal()
	{
		_final = true;
	}

	/// <summary>Records text the session read.</summary>
	/// <param name="text">The text, as the read engine delivers it.</param>
	/// <returns>A task that completes when the text was recorded or held back.</returns>
	/// <exception cref="NetTillerException">The transcript could not be kept; the first time only.</exception>
	internal async ValueTask ReadAsync(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length == 0)
		{
			return;
		}

		bool raise;
		await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			if (_stopped)
			{
				return;
			}

			string released = _stream.Push(text);
			if (released.Length > 0)
			{
				await AppendLockedAsync(TranscriptDirection.Read, released).ConfigureAwait(false);
			}

			raise = ConsumeFailure();
		}
		finally
		{
			_ = _gate.Release();
		}

		ThrowIf(raise);
	}

	/// <summary>Records text the session wrote, when writes are recorded or the session is closing.</summary>
	/// <param name="text">The text that was written.</param>
	/// <returns>A task that completes when the text was recorded.</returns>
	/// <exception cref="NetTillerException">The transcript could not be kept; the first time only.</exception>
	internal async ValueTask WriteAsync(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length == 0 || !(_recordWrites || _final))
		{
			return;
		}

		await RecordWriteAsync(_secrets.Scrub(text)).ConfigureAwait(false);
	}

	/// <summary>Records a secret the session typed: the mask and the line end, whatever the secret was.</summary>
	/// <param name="terminator">What ended the line.</param>
	/// <returns>A task that completes when the text was recorded.</returns>
	/// <exception cref="NetTillerException">The transcript could not be kept; the first time only.</exception>
	/// <remarks>The text is not scrubbed but replaced: a secret too short to be masked in running text (see <see cref="SecretSet"/>) must not reach the transcript when it is typed on purpose.</remarks>
	internal async ValueTask WriteSecretAsync(string terminator)
	{
		ArgumentNullException.ThrowIfNull(terminator);

		if (!(_recordWrites || _final))
		{
			return;
		}

		await RecordWriteAsync(SecretSet.MASK + terminator).ConfigureAwait(false);
	}

	/// <summary>Records that an operation or the opening of the session failed.</summary>
	/// <param name="exception">The failure; only its sanitized description is recorded.</param>
	/// <returns>A task that completes when the event was recorded. It never throws: a failure of the transcript here is the one the caller is already reporting.</returns>
	internal async ValueTask ErrorAsync(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			if (_stopped || ReferenceEquals(_lastError, exception))
			{
				return;
			}

			_lastError = exception;
			await AppendLockedAsync(TranscriptDirection.Error, DeviceExceptionSanitizer.DescribeMasked(exception, classifier: null, MaskError).ToString()).ConfigureAwait(false);
			_ = ConsumeFailure();
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	// The message of a failure, masked before it is cut: with the secrets of the session and, when the client gave them, those of the call and its domain.
	private string MaskError(string message)
	{
		string masked = _secrets.Scrub(message);
		return _callSecrets is null ? masked : _callSecrets().Mask(masked);
	}

	/// <summary>Ends the transcript: records what is still held back (masked), the close, and disposes the transcript.</summary>
	/// <returns>A task that completes when the transcript is closed. It never throws, and a second call does nothing.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing never fails the session: a transcript that cannot be closed is logged.")]
	public async ValueTask DisposeAsync()
	{
		await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			if (_closed)
			{
				return;
			}

			_closed = true;
			if (!_stopped)
			{
				// What is held back can no longer turn out to be something else: it is masked whole.
				if (_stream.HasHeldText)
				{
					await AppendLockedAsync(TranscriptDirection.Read, _stream.Complete()).ConfigureAwait(false);
				}

				// A sink that did not answer the entry above has failed: the entry of the close is not tried on it, so a hung sink costs one time bound and not two.
				if (!_stopped)
				{
					await AppendLockedAsync(TranscriptDirection.Close, text: null).ConfigureAwait(false);
				}
			}

			_stopped = true;
		}
		finally
		{
			_ = _gate.Release();
		}

		try
		{
			await _transcript.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			TelemetryLog.TranscriptUnavailable(_logger, _sessionId, TranscriptFailureCause.Close, DeviceExceptionSanitizer.Describe(ex).ExceptionType);
		}
	}

	private async ValueTask RecordWriteAsync(string text)
	{
		bool raise;
		await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			if (_stopped)
			{
				return;
			}

			await AppendLockedAsync(TranscriptDirection.Write, text).ConfigureAwait(false);
			raise = ConsumeFailure();
		}
		finally
		{
			_ = _gate.Release();
		}

		ThrowIf(raise);
	}

	private ValueTask AppendLockedAsync(TranscriptDirection direction, string? text) => AppendLockedAsync(new TranscriptEntry(Elapsed, direction, text));

	/// <summary>Appends an entry under the gate and notes a failure of the transcript, including a sink that does not answer within the time bound.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a sink throws is a failure of the transcript, reported as the fixed failure; its text is not passed on.")]
	private async ValueTask AppendLockedAsync(TranscriptEntry entry)
	{
		try
		{
			await AppendBoundedAsync(entry).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_failed = true;
			_stopped = true;
			TelemetryLog.TranscriptUnavailable(_logger, _sessionId, TranscriptFailureCause.Write, DeviceExceptionSanitizer.Describe(ex).ExceptionType);
			return;
		}

		if (_transcript is ISessionTranscriptFaults { IsFaulted: true })
		{
			// The transcript has logged the cause itself; nothing more is kept from here on.
			_failed = true;
			_stopped = true;
		}
	}

	/// <summary>Appends an entry and waits for the sink at most the time bound.</summary>
	/// <param name="entry">The entry.</param>
	/// <returns>A task that completes when the sink accepted the entry.</returns>
	/// <exception cref="TimeoutException">The sink did not answer in time. The append that was left behind keeps running; if it fails later, the failure is read and dropped.</exception>
	private async ValueTask AppendBoundedAsync(TranscriptEntry entry)
	{
		// The token is not the caller's: the entries a session writes while it is being cancelled are recorded on purpose.
		ValueTask append = _transcript.AppendAsync(entry, CancellationToken.None);
		if (append.IsCompleted)
		{
			// The normal case: a sink that answers at once costs no timer.
			await append.ConfigureAwait(false);
			return;
		}

		Task pending = append.AsTask();
		try
		{
			await pending.WaitAsync(_limit, _timeProvider).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			if (!pending.IsCompleted)
			{
				ObserveLaterFault(pending);
				throw;
			}

			// The sink answered in the instant between the timer and this handler: its own outcome counts.
			await pending.ConfigureAwait(false);
		}
	}

	/// <summary>Reads the failure of an append that nobody waits for any more, so that it is not left unobserved.</summary>
	/// <param name="abandoned">The append.</param>
	private static void ObserveLaterFault(Task abandoned) =>
		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	/// <summary>Gets the time bound for the options: the close timeout of the session, or the default when it is not a usable time.</summary>
	/// <param name="configured">The close timeout of the options.</param>
	/// <returns>A positive time span that a timer accepts. The composite of sinks and the audit filter derive their bounds from it, so that they follow the rule of the session.</returns>
	internal static TimeSpan LimitOf(TimeSpan configured) =>
		configured > TimeSpan.Zero && configured <= _maxLimit ? configured : NetTillerOptions.DefaultSessionCloseTimeout;

	/// <summary>Decides whether the failure of the transcript is raised now: once, and not while the session closes.</summary>
	/// <returns><see langword="true"/> when the caller throws.</returns>
	private bool ConsumeFailure()
	{
		if (!_failed || _failureRaised)
		{
			return false;
		}

		// A close never throws and must still send the logout: the failure is in the log.
		_failureRaised = true;
		return !_final;
	}

	private static void ThrowIf(bool raise)
	{
		if (raise)
		{
			throw new NetTillerException(FAILURE_MESSAGE);
		}
	}
}
