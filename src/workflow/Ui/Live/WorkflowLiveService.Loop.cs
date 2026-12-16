// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Live;

internal sealed partial class WorkflowLiveService
{
	// One session follows one instance until its last subscription ends. It never ends by itself.
	private async Task RunAsync(Session session)
	{
		CancellationToken lifetime = session.Token;

		try
		{
			await InitializeAsync(lifetime).ConfigureAwait(false);

			PlanKind? previous = null;

			while (!lifetime.IsCancellationRequested)
			{
				Plan plan;
				CancellationTokenSource planSource;

				lock (_gate)
				{
					plan = Decide(session);
					planSource = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
					session.PlanSource = planSource;

					// What was missed while nothing was followed is read as soon as it is followed again.
					if (previous == PlanKind.Wait && plan.Kind != PlanKind.Wait)
					{
						session.NeedsResync = true;
					}
				}

				previous = plan.Kind;
				Interlocked.Increment(ref _plansStarted);
				PublishState();

				try
				{
					switch (plan.Kind)
					{
						case PlanKind.Poll:
							await PollAsync(session, plan.Interval, planSource.Token).ConfigureAwait(false);
							break;

						case PlanKind.Push:
							await PushAsync(session, planSource.Token).ConfigureAwait(false);
							break;

						default:
							await new TaskCompletionSource().Task.WaitAsync(planSource.Token).ConfigureAwait(false);
							break;
					}
				}
				catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
				{
					// The plan changed, which is why it was canceled.
				}
				finally
				{
					lock (_gate)
					{
						if (ReferenceEquals(session.PlanSource, planSource))
						{
							session.PlanSource = null;
						}
					}

					planSource.Dispose();
				}
			}
		}
		catch (OperationCanceledException)
		{
			// The tab left the instance.
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A bug here stops following, which is better than ending the circuit.
			LogSessionFailed(_logger, session.InstanceId, exception);
		}
		finally
		{
			session.Dispose();
		}
	}

	// What to do now, from what the user chose and what the tab and the API allow. Called under the lock.
	private Plan Decide(Session session)
	{
		if (_signInRequired)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.SignInRequired, null);
		}

		if (session.Gone)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.Idle, null);
		}

		bool polls = _choice.IsOff && session.Subscribers.Any(static subscription => subscription.Options.PollsWhenOff);

		if (_choice.IsOff && !polls)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.Off, null);
		}

		if (!_visible)
		{
			return new Plan(PlanKind.Wait, WorkflowLiveMode.Paused, null);
		}

		if (polls)
		{
			return new Plan(PlanKind.Poll, WorkflowLiveMode.Polling, _defaultInterval);
		}

		if (_choice.IsLive)
		{
			return PushUsable
				? new Plan(PlanKind.Push, WorkflowLiveMode.Live, null)
				: new Plan(PlanKind.Poll, WorkflowLiveMode.Polling, _defaultInterval);
		}

		return new Plan(PlanKind.Poll, WorkflowLiveMode.Polling, _choice.Interval);
	}

	private async Task PollAsync(Session session, TimeSpan? interval, CancellationToken cancellationToken)
	{
		TimeSpan every = interval ?? _defaultInterval;

		if (TakeResync(session))
		{
			await DispatchAsync(session, WorkflowLiveRefreshReason.Resync, timedOnly: false).WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		while (true)
		{
			// The next look is an interval after the last one has ended, so a slow read never piles up.
			await PauseAsync(every, cancellationToken).ConfigureAwait(false);
			await DispatchAsync(session, WorkflowLiveRefreshReason.Poll, timedOnly: false).WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// Follows the stream. It returns only when the plan has to be decided again, which is when the stream is refused or the
	// sign-in has ended: every other failure is waited out with polling and tried again.
	private async Task PushAsync(Session session, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			// The stream's first item is the resync.
			session.NeedsResync = false;
			session.StreamUp = false;
			session.StreamFailed = false;
		}

		using CancellationTokenSource push = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task timed = TimedAsync(session, push.Token);

		try
		{
			while (true)
			{
				if (await TryFollowAsync(session, push.Token).ConfigureAwait(false) is { } stop)
				{
					stop();
					return;
				}

				SetStream(session, up: false);

				TimeSpan retry;
				lock (_gate)
				{
					retry = session.Retry;
					session.Retry = TimeSpan.FromTicks(Math.Min((retry * 2).Ticks, LongestRetry.Ticks));
				}

				// While the stream is down the screens are read at the default interval, until it is time to try again.
				using CancellationTokenSource pause = new(retry, _clock);
				using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(push.Token, pause.Token);

				try
				{
					await PollAsync(session, _defaultInterval, waiting.Token).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (!push.IsCancellationRequested)
				{
					// Time to open the stream again.
				}
			}
		}
		finally
		{
			await push.CancelAsync().ConfigureAwait(false);

			try
			{
				await timed.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// Ended with the stream.
			}
		}
	}

	// Reads the stream until it ends or fails. Returns what to do about it when that is more than trying again.
	private async Task<Action?> TryFollowAsync(Session session, CancellationToken cancellationToken)
	{
		using CancellationTokenSource attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using ITimer connecting = _clock.CreateTimer(static state => ((CancellationTokenSource)state!).Cancel(), attempt, ConnectTimeout, Timeout.InfiniteTimeSpan);

		try
		{
			await foreach (WorkflowLiveEvent item in _client.WatchWorkflowEventsAsync(session.TaskHub, session.InstanceId, attempt.Token).ConfigureAwait(false))
			{
				connecting.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
				Interlocked.Increment(ref _streamItems);

				if (item.Kind == WorkflowLiveEventKind.Resync)
				{
					// The stream answers: the pause before the next attempt starts again from the first one.
					lock (_gate)
					{
						session.Retry = FirstRetry;
					}

					SetStream(session, up: true);
					_ = DispatchAsync(session, WorkflowLiveRefreshReason.Resync, timedOnly: false);
				}
				else
				{
					_ = DispatchAsync(session, WorkflowLiveRefreshReason.Change, timedOnly: false);
				}
			}
		}
		catch (Exception) when (cancellationToken.IsCancellationRequested)
		{
			// However the read ended, the plan that asked for it is over.
			throw new OperationCanceledException(cancellationToken);
		}
		catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
		{
			return SignInNeeded;
		}
		catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
		{
			return () => Gone(session);
		}
		catch (HttpRequestException exception) when (exception.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotImplemented)
		{
			return StreamRefused;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A lost connection, a server that stopped, a proxy's page, a stream that said nothing in time.
			LogStreamFailed(_logger, session.InstanceId, exception);
		}

		return null;
	}

	// While the stream is open, a subscriber that the stream tells nothing about (a log) is asked on a timer. While it is
	// down, polling asks everybody.
	private async Task TimedAsync(Session session, CancellationToken cancellationToken)
	{
		while (true)
		{
			await PauseAsync(TimedInterval, cancellationToken).ConfigureAwait(false);

			bool due;
			lock (_gate)
			{
				due = session.StreamUp && session.Subscribers.Any(static subscription => subscription.Options.TimedWhileLive);
			}

			if (due)
			{
				await DispatchAsync(session, WorkflowLiveRefreshReason.Poll, timedOnly: true).WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task PauseAsync(TimeSpan duration, CancellationToken cancellationToken)
	{
		TaskCompletionSource elapsed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using ITimer timer = _clock.CreateTimer(static state => ((TaskCompletionSource)state!).TrySetResult(), elapsed, duration, Timeout.InfiniteTimeSpan);

		await elapsed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	private bool TakeResync(Session session)
	{
		lock (_gate)
		{
			bool needed = session.NeedsResync;
			session.NeedsResync = false;
			return needed;
		}
	}
}
