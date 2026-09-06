// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// One run of a <see cref="FleetRunner"/>: the workers that take the targets, the result slot of every target, and what happens when the run is cancelled or a target fails.
/// </summary>
/// <typeparam name="T">The type the operation returns.</typeparam>
/// <remarks>
/// <para>
/// <b>Workers.</b> A fixed number of workers (the degree of parallelism, or fewer when there are fewer targets) take the next target from a shared counter, run it to its result, and take the next. The workers start on the thread
/// pool, never on the thread that started the run, so the part of a call that precedes its first await (a client or an operation that completes or blocks at once) neither holds the caller nor runs the places of the run one after another.
/// A worker awaits the call it started until the call ends, whatever became of the run in the meantime, so the outcome of every call is read by the code that started it and a call that was given up on cannot leave a failure unread.
/// </para>
/// <para>
/// <b>Results.</b> Each target has one slot, filled once under <see cref="_gate"/>: by its worker when the call ends, or, for every slot still empty, by the cancellation, which fills them at once and completes the run. A worker that
/// ends a call after the cancellation finds its slot full and drops the result. Filling a slot also writes the result to the stream when the run has one, and the last slot completes the run and the stream. A run with a stream keeps
/// no result of its own, so the values of a large fleet are held by the caller that reads them and not by the run; a run without a stream keeps the results for the list it returns. Both kinds keep one more slot for each target, the value
/// noted for the cancellation (see below): an array as long as the list of targets, whose element is cleared when the result of its target is recorded, so a run holds at most one value of the operation per target that has not ended, which
/// for a large value type is as many times the size of the type as there are targets, even in a run that streams.
/// </para>
/// <para>
/// <b>The cancellation and a call that is ending.</b> Under the same lock, the run notes when an attempt of a call starts, when the operation of the attempt returns (with the value it returned) and when the call ends (with the value the client
/// returned, or without one when it failed or was cancelled). The cancellation fills a slot whose operation returned and whose call has not ended as <see cref="FleetOutcome.Succeeded"/> with that value and
/// <see cref="FleetResult{T}.CloseCancelled"/>: the call is ending (the session closes, and the client takes its last steps), the run does not wait for it, and what it ends with is read and dropped. A slot whose call ended well but whose worker
/// has not recorded the result yet is filled as <see cref="FleetOutcome.Succeeded"/> without the flag, with the value the client returned. Every other empty slot is filled as <see cref="FleetOutcome.Cancelled"/>, with no value: that includes a
/// slot whose call ended badly (it failed, or was cut short) and whose worker has not recorded the result yet, even when its operation had returned before, because the call did not deliver that value. The value a slot holds for this is released
/// when the slot is filled.
/// </para>
/// <para>
/// <b>What the cancellation cannot tell.</b> (1) The value of the flagged result is the one the operation returned. A host filter of the client (<see cref="INetTillerOperationFilter"/>) can replace it after the continuation, or fail after the
/// cancellation; neither is seen by the run, so the value a flagged result holds and the one a target would have ended with can differ, and a failure after the cancellation is never reported. (2) A host filter can also run the continuation
/// more than once (a retry): the note of an attempt is reset when the next attempt starts running its operation, so a cancellation during a later attempt reports the target as cancelled and not as succeeded with the value of an earlier attempt.
/// What the filter does between the end of one attempt and the start of the operation of the next (a pause, a new session) is not seen: a cancellation in that window still reports the earlier value, flagged. (3) The cancellation callback of the
/// run is registered before any call is made, so the token runs it after the callbacks registered later, in practice. A step after the operation that observes the token can end its call (and note it) before the run fills the slot, and the
/// target is then reported as cancelled, or as succeeded without the flag, instead of with it: for such a target the result depends on how fast the step reacts, and the closes that the tests use ignore the token for that reason.
/// </para>
/// <para>
/// <b>Stopping.</b> After the first failure with <see cref="FleetOptions.StopOnFirstFailure"/>, the run is stopped in the same step, under <see cref="_gate"/>, that records the failure: the targets nobody has taken are skipped at once
/// and no worker takes another. A worker records the start of a target under the same lock and skips the target instead when the run has stopped, so a target is started before the failure is recorded or not at all, and no start is
/// recorded after a consumer can see the failure that stopped the run. A target whose start was recorded goes on to the end, and its call can still reach the client a moment after the failure became visible.
/// </para>
/// </remarks>
internal sealed class FleetRun<T>
{
	private readonly INetTillerClient _client;

	private readonly TimeProvider _timeProvider;

	private readonly DeviceTarget[] _targets;

	private readonly Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> _operation;

	private readonly FleetOptions _options;

	private readonly CancellationToken _cancellationToken;

	private readonly ChannelWriter<FleetResult<T>>? _stream;

	private readonly CancellationTokenSource? _abort;

	private readonly Lock _gate = new();

	private readonly FleetResult<T>?[]? _results;

	private readonly bool[] _filled;

	private readonly CallPhase[] _phase;

	private readonly T?[] _values;

	private readonly DateTimeOffset?[] _startedAt;

	private readonly long[] _startTimestamps;

	private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private CancellationTokenRegistration _registration;

	private int _remaining;

	private int _next;

	private bool _stopped;

	/// <summary>How far the call for a target has come, as far as the cancellation needs to tell.</summary>
	private enum CallPhase : byte
	{
		/// <summary>The call is not started, or its operation has not returned.</summary>
		Running,

		/// <summary>The operation returned, and the call has not ended: the session is closing, or the client takes its last steps.</summary>
		OperationReturned,

		/// <summary>The call ended and returned a value; the worker has not recorded the result yet. A cancellation reports the value of the call, without the flag.</summary>
		Succeeded,

		/// <summary>The call ended without a value (it failed or was cancelled); the worker has not recorded the result yet. A cancellation reports the target as cancelled and drops the value an earlier return of the operation held.</summary>
		Ended,
	}

	/// <summary>Initializes a new instance of the <see cref="FleetRun{T}"/> class.</summary>
	/// <param name="client">The client every target is run through.</param>
	/// <param name="timeProvider">The clock of the times and of the limit of a target.</param>
	/// <param name="targets">The targets of the run, none of them <see langword="null"/>.</param>
	/// <param name="operation">The operation of the run.</param>
	/// <param name="options">The options of the run.</param>
	/// <param name="cancellationToken">The token that cancels the run; when <paramref name="abort"/> is given, the token of that source.</param>
	/// <param name="stream">The writer that receives every result as it is recorded, in which case the run keeps no result of its own, or <see langword="null"/> when the caller reads the results at the end.</param>
	/// <param name="abort">The source behind <paramref name="cancellationToken"/> when the run itself has to be able to cancel it (a caller that stops reading the stream); it is disposed when the run is over.</param>
	internal FleetRun(
		INetTillerClient client,
		TimeProvider timeProvider,
		DeviceTarget[] targets,
		Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>> operation,
		FleetOptions options,
		CancellationToken cancellationToken,
		ChannelWriter<FleetResult<T>>? stream = null,
		CancellationTokenSource? abort = null)
	{
		_client = client;
		_timeProvider = timeProvider;
		_targets = targets;
		_operation = operation;
		_options = options;
		_cancellationToken = cancellationToken;
		_stream = stream;
		_abort = abort;
		_results = stream is null ? new FleetResult<T>?[targets.Length] : null;
		_filled = new bool[targets.Length];
		_phase = new CallPhase[targets.Length];
		_values = new T?[targets.Length];
		_startedAt = new DateTimeOffset?[targets.Length];
		_startTimestamps = new long[targets.Length];
		_remaining = targets.Length;
	}

	/// <summary>Gets whether every target has a result (or the run failed).</summary>
	/// <value><see langword="true"/> once the run is complete.</value>
	internal bool IsCompleted => _completed.Task.IsCompleted;

	/// <summary>Gets the results, one per target, in the order of the targets.</summary>
	/// <value>The results; valid only when the run is complete, and only for a run without a stream.</value>
	/// <exception cref="InvalidOperationException">The run hands its results to a stream and keeps none.</exception>
	internal IReadOnlyList<FleetResult<T>> Results => _results is null
		? throw new InvalidOperationException("A run that hands its results to a stream keeps none of its own.")
		: Array.AsReadOnly(Array.ConvertAll(_results, static result => result!));

	/// <summary>Starts the workers, or finishes at once when there is nothing to run or the token is already cancelled.</summary>
	internal void Start()
	{
		if (_targets.Length == 0)
		{
			CompleteRun();
			Release();
			return;
		}

		// The callback runs on the thread that cancels (or at once, when the token is already cancelled); it only fills the empty slots under the lock.
		_registration = _cancellationToken.Register(static state => ((FleetRun<T>)state!).CancelRemaining(), this);
		if (_cancellationToken.IsCancellationRequested)
		{
			// A thread that cancels sets the flag before it runs the callbacks, so the callback may not have run yet, and disposing the registration below removes it. Filling the empty slots here makes the run complete whichever came
			// first; when the callback already ran this finds nothing to do.
			CancelRemaining();
			Release();
			return;
		}

		int count = Math.Min(_options.MaxDegreeOfParallelism, _targets.Length);
		Task[] workers = new Task[count];
		for (int worker = 0; worker < count; worker++)
		{
			workers[worker] = Task.Run(WorkerAsync);
		}

		_ = SuperviseAsync(workers);
	}

	/// <summary>Waits until every target has a result.</summary>
	/// <returns>A task that completes when the run is complete, and faults when the run itself failed.</returns>
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task belongs to this run: it is the completion source that the run itself completes, and no other code can complete it.")]
	internal async Task WaitAsync() => await _completed.Task.ConfigureAwait(false);

	/// <summary>Cancels the run on behalf of a caller that stopped reading it: the calls in flight are cancelled, and no further target is started.</summary>
	internal void Abort()
	{
		if (_abort is null)
		{
			return;
		}

		try
		{
			_abort.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The workers are done and released the source: there is nothing left to cancel.
		}
	}

	private async Task WorkerAsync()
	{
		while (!_cancellationToken.IsCancellationRequested)
		{
			int index = Interlocked.Increment(ref _next) - 1;
			if (index >= _targets.Length)
			{
				return;
			}

			FleetResult<T>? result = await RunTargetAsync(index).ConfigureAwait(false);
			if (result is null)
			{
				continue;
			}

			if (_options.StopOnFirstFailure && result.Outcome is FleetOutcome.Failed or FleetOutcome.TimedOut)
			{
				Stop(result);
			}
			else
			{
				_ = TryRecord(result);
			}
		}
	}

	/// <summary>Runs one target: the call of the client under the limit of the target, until the call ends.</summary>
	/// <param name="index">The index of the target.</param>
	/// <returns>The result, or <see langword="null"/> when the slot of the target was already filled (by the cancellation) or the run had stopped (the target is skipped), so that the call was not started.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure of a target is its result: nothing a call throws may end the worker, or the run would never complete.")]
	private async Task<FleetResult<T>?> RunTargetAsync(int index)
	{
		DeviceTarget target = _targets[index];
		DateTimeOffset startedAt = _timeProvider.GetUtcNow();
		long timestamp = _timeProvider.GetTimestamp();
		lock (_gate)
		{
			// The start is recorded under the lock that the cancellation and the stop fill the slots under: either they see a started target, or the call is never started.
			if (_filled[index])
			{
				return null;
			}

			if (_stopped)
			{
				_ = RecordLocked(NotStarted(index, FleetOutcome.Skipped));
				return null;
			}

			_startedAt[index] = startedAt;
			_startTimestamps[index] = timestamp;
		}

		CancellationTokenSource? limit = null;
		CancellationTokenSource? linked = null;
		try
		{
			CancellationToken token = _cancellationToken;
			if (_options.PerTargetTimeout is { } timeout)
			{
				limit = new CancellationTokenSource(timeout, _timeProvider);
				linked = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken, limit.Token);
				token = linked.Token;
			}

			T value = await CallAsync(index, target, token).ConfigureAwait(false);
			return Finished(index, startedAt, timestamp, FleetOutcome.Succeeded, value, error: null);
		}
		catch (OperationCanceledException) when (_cancellationToken.IsCancellationRequested)
		{
			return Finished(index, startedAt, timestamp, FleetOutcome.Cancelled, default, error: null);
		}
		catch (OperationCanceledException) when (limit is { IsCancellationRequested: true })
		{
			return Finished(index, startedAt, timestamp, FleetOutcome.TimedOut, default, new TimeoutException("The target did not finish within the time limit of a target of the run."));
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Finished(index, startedAt, timestamp, FleetOutcome.Failed, default, ex);
		}
		finally
		{
			linked?.Dispose();
			limit?.Dispose();
		}
	}

	/// <summary>Calls the client for a target, and notes under the lock of the run when the operation returns and when the call ends; a refusal that the client throws before it returns a task becomes the failure of the returned task.</summary>
	/// <param name="index">The index of the target.</param>
	/// <param name="target">The target.</param>
	/// <param name="cancellationToken">The token of the call.</param>
	/// <returns>The value the client returned.</returns>
	private async Task<T> CallAsync(int index, DeviceTarget target, CancellationToken cancellationToken)
	{
		T? value = default;
		bool succeeded = false;
		try
		{
			T result = await _client.ExecuteAsync(
				target,
				async (session, token) =>
				{
					// A host filter can run this more than once: what an earlier attempt returned is not the state of the attempt that starts now.
					NoteAttemptStarted(index);
					T returned = await _operation(target, session, token).ConfigureAwait(false);
					NoteOperationReturned(index, returned);
					return returned;
				},
				cancellationToken).ConfigureAwait(false);
			value = result;
			succeeded = true;
			return result;
		}
		finally
		{
			NoteCallEnded(index, succeeded, value);
		}
	}

	/// <summary>Notes that an attempt of the call of a target starts, which forgets what an earlier attempt returned, unless the slot is already filled.</summary>
	/// <param name="index">The index of the target.</param>
	private void NoteAttemptStarted(int index)
	{
		lock (_gate)
		{
			if (_filled[index])
			{
				return;
			}

			_phase[index] = CallPhase.Running;
			_values[index] = default;
		}
	}

	/// <summary>Notes that the operation of a target returned and keeps its value until the slot is filled, unless the slot is already filled.</summary>
	/// <param name="index">The index of the target.</param>
	/// <param name="value">What the operation returned.</param>
	private void NoteOperationReturned(int index, T value)
	{
		lock (_gate)
		{
			if (_filled[index])
			{
				return;
			}

			_phase[index] = CallPhase.OperationReturned;
			_values[index] = value;
		}
	}

	/// <summary>Notes that the call of a target ended, with the value the client returned when it did not fail, unless the slot is already filled.</summary>
	/// <param name="index">The index of the target.</param>
	/// <param name="succeeded"><see langword="true"/> when the client returned a value.</param>
	/// <param name="value">The value the client returned; ignored when <paramref name="succeeded"/> is <see langword="false"/>.</param>
	private void NoteCallEnded(int index, bool succeeded, T? value)
	{
		lock (_gate)
		{
			if (_filled[index])
			{
				return;
			}

			_phase[index] = succeeded ? CallPhase.Succeeded : CallPhase.Ended;
			_values[index] = succeeded ? value : default;
		}
	}

	private FleetResult<T> Finished(int index, DateTimeOffset startedAt, long timestamp, FleetOutcome outcome, T? value, Exception? error) =>
		new()
		{
			Index = index,
			Target = _targets[index],
			Outcome = outcome,
			Value = value,
			Error = error,
			StartedAt = startedAt,
			Duration = _timeProvider.GetElapsedTime(timestamp),
		};

	private FleetResult<T> NotStarted(int index, FleetOutcome outcome) => new() { Index = index, Target = _targets[index], Outcome = outcome };

	/// <summary>Ends the run after a failure: nothing is started any more, the failure is recorded, and the targets nobody took are skipped.</summary>
	private void Stop(FleetResult<T> failure)
	{
		// The flag, the counter and the failure are one step: a worker records the start of a target under the same lock, so it either did so before the failure is recorded or finds the flag and skips the target.
		lock (_gate)
		{
			_stopped = true;
			int taken = Math.Min(Interlocked.Exchange(ref _next, _targets.Length), _targets.Length);
			_ = RecordLocked(failure);
			for (int index = taken; index < _targets.Length; index++)
			{
				_ = RecordLocked(NotStarted(index, FleetOutcome.Skipped));
			}
		}
	}

	/// <summary>Fills the slot of a target unless it is full.</summary>
	/// <param name="result">The result.</param>
	/// <returns><see langword="true"/> when the result was recorded; <see langword="false"/> when the slot was full and the result is dropped.</returns>
	private bool TryRecord(FleetResult<T> result)
	{
		lock (_gate)
		{
			return RecordLocked(result);
		}
	}

	private bool RecordLocked(FleetResult<T> result)
	{
		if (_filled[result.Index])
		{
			return false;
		}

		_filled[result.Index] = true;
		_values[result.Index] = default;
		if (_results is not null)
		{
			_results[result.Index] = result;
		}

		_ = _stream?.TryWrite(result);
		if (--_remaining == 0)
		{
			CompleteRun();
		}

		return true;
	}

	/// <summary>
	/// Reports every target without a result and completes the run: a target whose operation returned and whose call is still ending as succeeded with the value of the operation and the cancelled close, a target whose call just ended well as
	/// succeeded, and every other target as cancelled, with the start of the ones whose call was started.
	/// </summary>
	private void CancelRemaining()
	{
		lock (_gate)
		{
			for (int index = 0; index < _filled.Length; index++)
			{
				if (_filled[index])
				{
					continue;
				}

				bool started = _startedAt[index] is not null;
				CallPhase phase = _phase[index];
				bool returned = phase is CallPhase.OperationReturned or CallPhase.Succeeded;
				_ = RecordLocked(new FleetResult<T>
				{
					Index = index,
					Target = _targets[index],
					Outcome = returned ? FleetOutcome.Succeeded : FleetOutcome.Cancelled,
					Value = returned ? _values[index] : default,
					CloseCancelled = phase == CallPhase.OperationReturned,
					StartedAt = _startedAt[index],
					Duration = started ? _timeProvider.GetElapsedTime(_startTimestamps[index]) : TimeSpan.Zero,
				});
			}
		}
	}

	private void CompleteRun()
	{
		_ = _stream?.TryComplete();
		_ = _completed.TrySetResult();
	}

	/// <summary>Waits for the workers, so that the registration and the source of the run are released when the last call has ended, not when the run returned.</summary>
	/// <param name="workers">The workers.</param>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A worker never throws for a target; anything else is a defect of the runner, and it is reported to the caller of the run instead of being left unread on the task of this method.")]
	private async Task SuperviseAsync(Task[] workers)
	{
		try
		{
			await Task.WhenAll(workers).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			Fail(ex);
		}
		finally
		{
			// The callback of the registration runs after the callbacks that were registered later (the calls in flight unwind in them), so the workers can all be done before it ran, and disposing the registration then would drop
			// it. Filling the empty slots here makes sure the run completes whichever came first; when the callback already ran this finds nothing to do.
			if (_cancellationToken.IsCancellationRequested)
			{
				CancelRemaining();
			}

			Release();
		}
	}

	private void Fail(Exception failure)
	{
		_ = _stream?.TryComplete(failure);
		_ = _completed.TrySetException(failure);

		// A streaming run reports the failure through the stream, and nobody awaits the completion then: reading the exception marks it observed. A caller that awaits the completion still gets it thrown.
		_ = _completed.Task.Exception;
	}

	private void Release()
	{
		_registration.Dispose();
		_abort?.Dispose();
	}
}
