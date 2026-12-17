// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Core;

internal sealed partial class FleetRun<T>
{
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
}
