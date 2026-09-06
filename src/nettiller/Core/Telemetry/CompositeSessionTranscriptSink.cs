// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// An <see cref="ISessionTranscriptSink"/> that hands the transcript of a session to several sinks: what the client gives its sessions when more than one sink is registered for the credential domain.
/// </summary>
/// <remarks>
/// <para>
/// <b>Fan-out.</b> A transcript is opened, appended to and disposed at every member at once, and in registration order: all members are asked before the first answer is awaited, so the waits do not add up. The
/// calls of the session are serialized by the recorder of the session and again by the composite, so every member sees the entries in one and the same order.
/// </para>
/// <para>
/// <b>The bound.</b> The session waits for each call at most <see cref="DeviceConnectionOptions.SessionCloseTimeout"/> and fails when a sink takes longer. The composite gives up on a member after nine tenths of that time
/// (<see cref="Cut"/>), so it always answers before the session gives up on it, and one slow member costs the session no more than one cut for each call, whatever the number of members. The time is derived from the bound
/// of the session by the rule the session uses (a value that is not positive, or too large for a timer, is the default bound).
/// </para>
/// <para>
/// <b>A member that fails.</b> A member whose call throws, whose transcript says through <see cref="ISessionTranscriptFaults"/> that it stopped, or that misses the cut, is left out for the rest of the session. It gets no
/// more entries, but it is disposed with the others; the abandoned call is not waited for any more and its later failure is read and dropped. The failure is logged once as the transcript failure of the session (event 9100,
/// the step and the type of the exception, never its text) unless the member logged it itself. The other members are not affected, and the call does not throw. The composite reports itself faulted, and so ends the
/// session once with the fixed failure of the transcript, only when no member is left; when no member can be opened, the open fails with the exception of the first member.
/// </para>
/// <para>
/// A caller that cancels is not a failure of a member: the cancellation reaches the caller and no member is left out for it. When the caller cancels the open, the transcripts that have opened are closed at once and under
/// the same cut as any other close, and a member that is still opening is closed when it has opened; the cancellation does not wait for either beyond the cut.
/// </para>
/// </remarks>
internal sealed class CompositeSessionTranscriptSink : ISessionTranscriptSink
{
	private readonly ISessionTranscriptSink[] _members;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="CompositeSessionTranscriptSink"/> class.</summary>
	/// <param name="members">The sinks, in registration order; at least one.</param>
	/// <param name="timeProvider">The clock of the cut.</param>
	/// <param name="limit">The close timeout of the session; the composite answers within nine tenths of it.</param>
	/// <param name="logger">The logger that reports a member that was left out, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException">An argument or a member is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="members"/> is empty.</exception>
	internal CompositeSessionTranscriptSink(IReadOnlyList<ISessionTranscriptSink> members, TimeProvider timeProvider, TimeSpan limit, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(members);
		ArgumentNullException.ThrowIfNull(timeProvider);
		if (members.Count == 0)
		{
			throw new ArgumentException("A composite needs at least one sink.", nameof(members));
		}

		foreach (ISessionTranscriptSink member in members)
		{
			ArgumentNullException.ThrowIfNull(member);
		}

		_members = [.. members];
		_timeProvider = timeProvider;
		_logger = logger ?? NullLogger.Instance;
		Cut = CutOf(limit);
	}

	/// <summary>Gets the sinks, in registration order.</summary>
	/// <value>The members.</value>
	internal IReadOnlyList<ISessionTranscriptSink> Members => _members;

	/// <summary>Gets how long the composite waits for a member before it leaves it out.</summary>
	/// <value>Nine tenths of the bound of the session.</value>
	internal TimeSpan Cut { get; }

	/// <summary>Gets the cut for a close timeout of the session.</summary>
	/// <param name="limit">The close timeout of the session.</param>
	/// <returns>Nine tenths of the bound that the session derives from <paramref name="limit"/>.</returns>
	internal static TimeSpan CutOf(TimeSpan limit) => TimeSpan.FromTicks(SessionTranscriptRecorder.LimitOf(limit).Ticks / 10 * 9);

	/// <inheritdoc/>
	/// <remarks>The members that cannot open a transcript are left out; the call fails only when none can.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it when the session ends.")]
	public async ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		Task<ISessionTranscript>[] opens = new Task<ISessionTranscript>[_members.Length];
		for (int index = 0; index < opens.Length; index++)
		{
			opens[index] = StartOpen(_members[index], session, cancellationToken);
		}

		List<ISessionTranscript> opened = new(opens.Length);
		List<Exception> failures = [];
		using Deadline deadline = new(Cut, _timeProvider, cancellationToken);
		for (int index = 0; index < opens.Length; index++)
		{
			Task<ISessionTranscript> open = opens[index];
			Exception? failure;
			try
			{
				failure = await FailureOfAsync(open, deadline, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// The caller canceled: what has opened is closed again and what is still opening is closed when it has opened. Every close starts before any is awaited, and none is waited for beyond the cut.
				Task[] disposals = StartDisposals(opened);
				for (int rest = index; rest < opens.Length; rest++)
				{
					CloseWhenOpened(opens[rest]);
				}

				await WaitForDisposalsAsync(disposals, session.SessionId, Cut, _timeProvider, _logger).ConfigureAwait(false);
				throw;
			}

			if (failure is null)
			{
				opened.Add(await open.ConfigureAwait(false));
				continue;
			}

			failures.Add(failure);
			TelemetryLog.TranscriptUnavailable(_logger, session.SessionId, TranscriptFailureCause.Open, DeviceExceptionSanitizer.Describe(failure).ExceptionType);
			if (!open.IsCompleted)
			{
				CloseWhenOpened(open);
			}
		}

		if (opened.Count == 0)
		{
			throw failures[0];
		}

		return new CompositeSessionTranscript(opened, session.SessionId, Cut, _timeProvider, _logger);
	}

	/// <summary>Waits for a call of a member until it has an outcome, the cut has passed, or the caller cancels.</summary>
	/// <param name="task">The call.</param>
	/// <param name="deadline">The cut, shared by the calls to all members.</param>
	/// <param name="caller">The token of the caller.</param>
	/// <returns>A task that returns <see langword="null"/> when the call succeeded, a <see cref="TimeoutException"/> when the cut passed, and otherwise the exception of the call.</returns>
	/// <exception cref="OperationCanceledException">The caller canceled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a member throws is a failure of that member, which is left out; its text is not passed on.")]
	internal static async ValueTask<Exception?> FailureOfAsync(Task task, Deadline deadline, CancellationToken caller)
	{
		if (!task.IsCompleted)
		{
			try
			{
				await task.WaitAsync(deadline.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (!task.IsCompleted)
			{
				// The cut passed, or the caller canceled, which the cut follows.
				caller.ThrowIfCancellationRequested();
				return new TimeoutException();
			}
			catch (Exception ex) when (task.IsCompleted && ex is not OutOfMemoryException)
			{
				// The outcome of the call is read below.
				_ = ex;
			}
		}

		if (task.IsFaulted)
		{
			// A member that throws the cancellation of the caller is cancelled by the caller, it has not failed.
			Exception failure = task.Exception!.InnerExceptions[0];
			if (failure is OperationCanceledException)
			{
				caller.ThrowIfCancellationRequested();
			}

			return failure;
		}

		if (task.IsCanceled)
		{
			caller.ThrowIfCancellationRequested();
			return new OperationCanceledException();
		}

		return null;
	}

	/// <summary>Reads the failure of a call that nobody waits for any more, so that it is not left unobserved.</summary>
	/// <param name="abandoned">The call.</param>
	internal static void ObserveLaterFault(Task abandoned) =>
		_ = abandoned.ContinueWith(
			static task => _ = task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a member throws is a failure of that member, which is left out; its text is not passed on.")]
	private static Task<ISessionTranscript> StartOpen(ISessionTranscriptSink sink, TranscriptSessionInfo session, CancellationToken cancellationToken)
	{
		try
		{
			return sink.OpenAsync(session, cancellationToken).AsTask();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Task.FromException<ISessionTranscript>(ex);
		}
	}

	/// <summary>Closes a transcript that a member opens after the caller stopped waiting for it, when it has opened; the call does not wait.</summary>
	/// <param name="open">The open that nobody waits for any more.</param>
	private static void CloseWhenOpened(Task<ISessionTranscript> open) => _ = DisposeWhenOpenedAsync(open);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transcript that opens after the caller stopped waiting is closed again; if that fails there is nobody to tell.")]
	private static async Task DisposeWhenOpenedAsync(Task<ISessionTranscript> open)
	{
		try
		{
			ISessionTranscript late = await open.ConfigureAwait(false);
			await late.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Starts the disposal of every transcript before any is awaited, so that the waits do not add up.</summary>
	/// <param name="transcripts">The transcripts, in registration order.</param>
	/// <returns>The disposals, in the same order.</returns>
	private static Task[] StartDisposals(List<ISessionTranscript> transcripts)
	{
		Task[] disposals = new Task[transcripts.Count];
		for (int index = 0; index < disposals.Length; index++)
		{
			disposals[index] = StartDispose(transcripts[index]);
		}

		return disposals;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a member throws is a failure of that member, which is left out; its text is not passed on.")]
	internal static Task StartDispose(ISessionTranscript transcript)
	{
		try
		{
			return transcript.DisposeAsync().AsTask();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Task.FromException(ex);
		}
	}

	/// <summary>
	/// Waits for disposals that have been started, together at most the cut, and logs each one that failed or did not finish. It never throws and never follows a token: a close is waited for even when the session is canceled.
	/// </summary>
	/// <param name="disposals">The disposals.</param>
	/// <param name="sessionId">The session, for the log.</param>
	/// <param name="cut">How long to wait, counted from the first wait and shared by all the disposals.</param>
	/// <param name="timeProvider">The clock of the cut.</param>
	/// <param name="logger">The logger that reports a close that failed.</param>
	/// <returns>A task that completes when every disposal has ended or the cut has passed.</returns>
	internal static async ValueTask WaitForDisposalsAsync(Task[] disposals, Guid sessionId, TimeSpan cut, TimeProvider timeProvider, ILogger logger)
	{
		using Deadline deadline = new(cut, timeProvider, CancellationToken.None);
		for (int index = 0; index < disposals.Length; index++)
		{
			Exception? failure = await FailureOfAsync(disposals[index], deadline, CancellationToken.None).ConfigureAwait(false);
			if (failure is not null)
			{
				TelemetryLog.TranscriptUnavailable(logger, sessionId, TranscriptFailureCause.Close, DeviceExceptionSanitizer.Describe(failure).ExceptionType);
				if (!disposals[index].IsCompleted)
				{
					ObserveLaterFault(disposals[index]);
				}
			}
		}
	}

	/// <summary>
	/// The cut: a token that is canceled when the cut passes, or when the caller cancels. The source and its timer exist only once a call has to be waited for, so a composite whose members answer at once costs no timer.
	/// </summary>
	/// <param name="cut">How long to wait.</param>
	/// <param name="timeProvider">The clock of the timer.</param>
	/// <param name="caller">The token of the caller, which the cut follows.</param>
	internal sealed class Deadline(TimeSpan cut, TimeProvider timeProvider, CancellationToken caller) : IDisposable
	{
		private CancellationTokenSource? _source;

		private CancellationTokenRegistration _registration;

		/// <summary>Gets the token of the cut; the first read starts the timer.</summary>
		/// <value>A token that is canceled at the cut or when the caller cancels.</value>
		public CancellationToken Token
		{
			get
			{
				if (_source is null)
				{
					_source = new CancellationTokenSource(cut, timeProvider);
					_registration = caller.Register(static state => ((CancellationTokenSource)state!).Cancel(), _source);
				}

				return _source.Token;
			}
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			_registration.Dispose();
			_source?.Dispose();
		}
	}
}

/// <summary>
/// The transcript of a session that a <see cref="CompositeSessionTranscriptSink"/> opened: it hands every entry to the members that are still in, and disposes them all.
/// </summary>
/// <remarks>
/// <para>See <see cref="CompositeSessionTranscriptSink"/> for what happens to a member that fails. One gate serializes the appends and the disposal, so that every member sees the entries in one order.</para>
/// </remarks>
internal sealed class CompositeSessionTranscript : ISessionTranscript, ISessionTranscriptFaults
{
	private readonly Member[] _members;

	private readonly Guid _sessionId;

	private readonly TimeSpan _cut;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "An append that still waits for the gate must find it usable after the transcript was disposed; a semaphore whose wait handle nobody asked for holds no unmanaged resource.")]
	private readonly SemaphoreSlim _gate = new(1, 1);

	private bool _disposed;

	private volatile bool _faulted;

	/// <summary>Initializes a new instance of the <see cref="CompositeSessionTranscript"/> class.</summary>
	/// <param name="transcripts">The transcripts that the members opened, in registration order.</param>
	/// <param name="sessionId">The session, for the log.</param>
	/// <param name="cut">How long to wait for a member.</param>
	/// <param name="timeProvider">The clock of the cut.</param>
	/// <param name="logger">The logger.</param>
	internal CompositeSessionTranscript(List<ISessionTranscript> transcripts, Guid sessionId, TimeSpan cut, TimeProvider timeProvider, ILogger logger)
	{
		_members = [.. transcripts.Select(static transcript => new Member(transcript))];
		_sessionId = sessionId;
		_cut = cut;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <inheritdoc/>
	public bool IsFaulted => _faulted;

	/// <inheritdoc/>
	public async ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (_disposed || _faulted)
			{
				return;
			}

			await FanOutAsync(entry, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing never fails the session: a member that cannot be closed is logged.")]
	public async ValueTask DisposeAsync()
	{
		await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
		try
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
		}
		finally
		{
			_ = _gate.Release();
		}

		// Every member is closed, the ones that were left out too; all closes start before the first answer is awaited, and none is waited for longer than the cut.
		Task[] disposals = new Task[_members.Length];
		for (int index = 0; index < disposals.Length; index++)
		{
			disposals[index] = CompositeSessionTranscriptSink.StartDispose(_members[index].Transcript);
		}

		await CompositeSessionTranscriptSink.WaitForDisposalsAsync(disposals, _sessionId, _cut, _timeProvider, _logger).ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a member throws is a failure of that member, which is left out; its text is not passed on.")]
	private static Task StartAppend(ISessionTranscript transcript, TranscriptEntry entry, CancellationToken cancellationToken)
	{
		try
		{
			// An append that has completed successfully gives the cached completed task, so a member that answers at once costs no allocation.
			return transcript.AppendAsync(entry, cancellationToken).AsTask();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Task.FromException(ex);
		}
	}

	private async ValueTask FanOutAsync(TranscriptEntry entry, CancellationToken cancellationToken)
	{
		Member[] active = [.. _members.Where(static member => !member.Dropped)];
		Task[] appends = new Task[active.Length];
		for (int index = 0; index < active.Length; index++)
		{
			appends[index] = StartAppend(active[index].Transcript, entry, cancellationToken);
		}

		using CompositeSessionTranscriptSink.Deadline deadline = new(_cut, _timeProvider, cancellationToken);
		for (int index = 0; index < active.Length; index++)
		{
			Exception? failure;
			try
			{
				failure = await CompositeSessionTranscriptSink.FailureOfAsync(appends[index], deadline, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// The caller canceled: no member is left out for it, and what is still running is read when it ends.
				for (int rest = index; rest < appends.Length; rest++)
				{
					if (!appends[rest].IsCompleted)
					{
						CompositeSessionTranscriptSink.ObserveLaterFault(appends[rest]);
					}
				}

				throw;
			}

			if (failure is not null)
			{
				Drop(active[index], failure, appends[index]);
			}
			else if (active[index].Transcript is ISessionTranscriptFaults { IsFaulted: true })
			{
				// The member logged the cause itself.
				active[index].Dropped = true;
			}
		}

		if (_members.All(static member => member.Dropped))
		{
			_faulted = true;
		}
	}

	private void Drop(Member member, Exception failure, Task append)
	{
		member.Dropped = true;
		TelemetryLog.TranscriptUnavailable(_logger, _sessionId, TranscriptFailureCause.Write, DeviceExceptionSanitizer.Describe(failure).ExceptionType);
		if (!append.IsCompleted)
		{
			CompositeSessionTranscriptSink.ObserveLaterFault(append);
		}
	}

	private sealed class Member(ISessionTranscript transcript)
	{
		public ISessionTranscript Transcript { get; } = transcript;

		public bool Dropped { get; set; }
	}
}
