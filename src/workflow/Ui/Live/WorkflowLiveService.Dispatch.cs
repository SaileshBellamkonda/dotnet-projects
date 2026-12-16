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
	// Asks the subscribers to read, merging with what is already waiting. The task completes once nothing is waiting.
	private Task DispatchAsync(Session session, WorkflowLiveRefreshReason reason, bool timedOnly)
	{
		TaskCompletionSource started;

		lock (_gate)
		{
			if (timedOnly)
			{
				if (session.PendingReason is null)
				{
					session.PendingReason = WorkflowLiveRefreshReason.Poll;
					session.PendingTimedOnly = true;
				}
			}
			else
			{
				session.PendingReason = session.PendingReason is { } pending && pending < reason ? pending : reason;
				session.PendingTimedOnly = false;
			}

			if (session.Draining is { } draining)
			{
				return draining;
			}

			started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			session.Draining = started.Task;
		}

		// Off the thread of the caller, which may be the one reading the stream.
		_ = Task.Run(() => DrainAsync(session, started), CancellationToken.None);

		return started.Task;
	}

	private async Task DrainAsync(Session session, TaskCompletionSource done)
	{
		try
		{
			while (true)
			{
				WorkflowLiveRefreshReason reason;
				Subscription[] targets;

				lock (_gate)
				{
					if (session.PendingReason is not { } pending || session.Ended)
					{
						session.PendingReason = null;
						session.PendingTimedOnly = false;
						session.Draining = null;
						return;
					}

					reason = pending;
					bool timedOnly = session.PendingTimedOnly;
					session.PendingReason = null;
					session.PendingTimedOnly = false;

					// What the user switched off is not read by itself, whoever else is polled for.
					bool off = _choice.IsOff;
					targets = [.. session.Subscribers.Where(subscription => subscription.Active
						&& (!timedOnly || subscription.Options.TimedWhileLive)
						&& (!off || subscription.Options.PollsWhenOff))];
				}

				foreach (Subscription subscription in targets)
				{
					if (!subscription.Active)
					{
						continue;
					}

					WorkflowLiveFollow follow = await AskAsync(subscription, reason, session).ConfigureAwait(false);

					if (follow == WorkflowLiveFollow.Finished)
					{
						subscription.Dispose();
					}
				}
			}
		}
		finally
		{
			done.TrySetResult();
		}
	}

	private async Task<WorkflowLiveFollow> AskAsync(Subscription subscription, WorkflowLiveRefreshReason reason, Session session)
	{
		try
		{
			return await subscription.Handler(reason, session.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (session.Token.IsCancellationRequested)
		{
			return WorkflowLiveFollow.Finished;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A subscriber that cannot keep this from throwing is asked again at the next change.
			LogHandlerFailed(_logger, session.InstanceId, exception);
			return WorkflowLiveFollow.Continue;
		}
	}

	private void SetStream(Session session, bool up)
	{
		lock (_gate)
		{
			session.StreamUp = up;
			session.StreamFailed = !up;
		}

		PublishState();
	}

	private void Remove(Subscription subscription)
	{
		Session session = subscription.Session;
		bool last;
		bool pollingEnded;

		lock (_gate)
		{
			if (!subscription.Active)
			{
				return;
			}

			bool polled = session.Subscribers.Any(static other => other.Options.PollsWhenOff);
			subscription.Active = false;
			session.Subscribers.Remove(subscription);
			last = session.Subscribers.Count == 0 && ReferenceEquals(_current, session);
			pollingEnded = polled && !session.Subscribers.Any(static other => other.Options.PollsWhenOff);

			if (last)
			{
				_current = null;
			}
		}

		if (last)
		{
			End(session);
		}
		else if (pollingEnded && !session.Ended)
		{
			// The last subscriber that polls when the user chose Off has gone, so the plan is no longer to poll.
			Replan(session);
		}

		PublishState();
	}

	// Ends a session: its subscribers are let go, and the stream and the timers stop.
	private void End(Session session)
	{
		CancellationTokenSource? plan;

		lock (_gate)
		{
			if (session.Ended)
			{
				return;
			}

			session.Ended = true;

			foreach (Subscription subscription in session.Subscribers)
			{
				subscription.Active = false;
			}

			session.Subscribers.Clear();

			if (ReferenceEquals(_current, session))
			{
				_current = null;
			}

			plan = session.PlanSource;
		}

		session.Cancel();
		CancelQuietly(plan);
		PublishState();
	}

	// What the plan was decided from has changed, so the plan that runs is canceled and decided again.
	private void Replan(Session? session)
	{
		CancellationTokenSource? plan;

		if (session is null)
		{
			return;
		}

		lock (_gate)
		{
			plan = session.PlanSource;
		}

		CancelQuietly(plan);
	}

	// A plan that ended meanwhile is already over, and the next one is decided from the new state.
	private static void CancelQuietly(CancellationTokenSource? plan)
	{
		try
		{
			plan?.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// Over already.
		}
	}
}
