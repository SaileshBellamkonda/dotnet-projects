// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Testing;

/// <content>Waiting for the engine.</content>
public sealed partial class WorkflowTestEnvironment
{
	/// <summary>Waits until no workflow, step or entity can run. It never moves the clock.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing is leased or claimable.</returns>
	/// <remarks>Work that waits for a time, such as a timer or a delayed retry, is left waiting, and no schedule fires.</remarks>
	/// <exception cref="WorkflowTestException">Thrown when there is still work after the real-time limit.</exception>
	public async Task RunToIdleAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();
		_ = await IdleAsync(includeSchedules: false, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Moves the clock forward, running what comes due on the way.</summary>
	/// <param name="by">How far to move the clock; zero runs only what is due now.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the clock has moved and nothing is left to run.</returns>
	/// <remarks>
	/// The clock stops at every time something is due, earliest first, and waits for the work that follows before it goes
	/// on. This is the only call that lets the schedules of a registered scheduler fire. Make one wait at a time.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="by"/> is negative.</exception>
	/// <exception cref="WorkflowTestException">Thrown when the work at one of those times is not done within the real-time limit.</exception>
	public async Task AdvanceAsync(TimeSpan by, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(by, TimeSpan.Zero);
		ThrowIfDisposed();

		DateTimeOffset target = _clock.GetUtcNow() + by;
		_store.SchedulesHeld = false;
		try
		{
			while (true)
			{
				InMemoryStoreActivity activity = await IdleAsync(_countsSchedules, cancellationToken).ConfigureAwait(false);
				DateTime? next = activity.NextScheduleAt is { } schedule && !(activity.NextDueAt <= schedule) ? schedule : activity.NextDueAt;
				if (next is not { } dueAt || Utc(dueAt) > target)
				{
					break;
				}

				_clock.AdvanceTo(Utc(dueAt));
			}

			_clock.AdvanceTo(target);
			_ = await IdleAsync(_countsSchedules, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_store.SchedulesHeld = true;
		}
	}

	/// <summary>Waits for a workflow instance to finish, skipping over the time it spends waiting.</summary>
	/// <param name="instanceId">The instance to wait for. An instance that continues as new is followed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the state the instance finished in, whether it completed or not.</returns>
	/// <remarks>
	/// Unless <see cref="WorkflowTestEnvironmentOptions.AutoSkip"/> is off, the clock jumps to the next time something is
	/// due whenever nothing can run: a timer, a delayed retry, an approval timeout or a delayed start. No schedule fires.
	/// Make one wait at a time.
	/// </remarks>
	/// <exception cref="ArgumentException">Thrown when <paramref name="instanceId"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="WorkflowTestException">Thrown when the instance has not finished within the real-time limit.</exception>
	public async Task<WorkflowSnapshot> WaitForCompletionAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ThrowIfDisposed();

		long started = TimeProvider.System.GetTimestamp();
		bool wasIdle = false;
		while (true)
		{
			// The work is read before the state, so that an instance that finishes in between is not skipped past.
			InMemoryStoreActivity activity = ReadActivity(includeSchedules: false);
			WorkflowSnapshot? state = await Client.GetStateAsync(instanceId, cancellationToken: cancellationToken).ConfigureAwait(false);
			if (state is not null && state.Status.IsTerminal())
			{
				return state;
			}

			if (activity.IsBusy || !wasIdle)
			{
				wasIdle = !activity.IsBusy;
			}
			else if (_autoSkip && activity.NextDueAt is { } dueAt)
			{
				_clock.AdvanceTo(Utc(dueAt));
				wasIdle = false;
			}

			if (IsTimedOut(started))
			{
				throw await StalledAsync($"Instance '{instanceId}' did not finish", instanceId, cancellationToken).ConfigureAwait(false);
			}

			await DelayAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// Looks until two looks in a row find nothing to do, so that work arriving between them is not missed.
	private async Task<InMemoryStoreActivity> IdleAsync(bool includeSchedules, CancellationToken cancellationToken)
	{
		long started = TimeProvider.System.GetTimestamp();
		bool wasIdle = false;
		while (true)
		{
			InMemoryStoreActivity activity = ReadActivity(includeSchedules);
			if (!activity.IsBusy && wasIdle)
			{
				return activity;
			}

			wasIdle = !activity.IsBusy;
			if (IsTimedOut(started))
			{
				throw await StalledAsync("The environment did not run to idle", instanceId: null, cancellationToken).ConfigureAwait(false);
			}

			await DelayAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private InMemoryStoreActivity ReadActivity(bool includeSchedules)
		=> _store.ReadActivity(includeSchedules, _countsApprovalNotices, _countsEntities);

	// Measured on the system clock: a skipped timer must not use up the limit.
	private bool IsTimedOut(long started) => TimeProvider.System.GetElapsedTime(started) >= _realTimeout;

	private static DateTimeOffset Utc(DateTime time) => new(DateTime.SpecifyKind(time, DateTimeKind.Utc));

	private static Task DelayAsync(CancellationToken cancellationToken)
		=> Task.Delay(_lookInterval, TimeProvider.System, cancellationToken);
}
