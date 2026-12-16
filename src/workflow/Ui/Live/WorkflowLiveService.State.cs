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
	private void SignInNeeded()
	{
		Session? session;

		lock (_gate)
		{
			_signInRequired = true;
			session = _current;
		}

		// The client reports a refusal itself; a client of a host's own may not.
		_sessionState?.ReportSignInRequired();
		Replan(session);
		PublishState();
	}

	private void StreamRefused()
	{
		Session? session;

		lock (_gate)
		{
			_pushRefused = true;
			session = _current;
		}

		Replan(session);
		PublishState();
	}

	private void Gone(Session session)
	{
		lock (_gate)
		{
			session.Gone = true;
		}

		Replan(session);
		PublishState();
	}

	private void OnHubSwitching()
	{
		Session? session;

		lock (_gate)
		{
			// What the API offers is learned again for the next hub.
			_capabilities = null;
			_pushRefused = false;
			session = _current;
		}

		if (session is not null)
		{
			End(session);
		}
	}

	private void OnSessionStateChanged(object? sender, EventArgs e) => SignInNeeded();

	private void OnAuthenticationStateChanged(Task<AuthenticationState> authenticationState) => _ = FollowSignInAsync(authenticationState);

	private async Task FollowSignInAsync(Task<AuthenticationState> authenticationState)
	{
		try
		{
			AuthenticationState state = await authenticationState.ConfigureAwait(false);

			// The circuit turned anonymous: its sign-in has ended, and a stream of it must not go on.
			if (state.User.Identity?.IsAuthenticated != true)
			{
				SignInNeeded();
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			LogSignInUnknown(_logger, exception);
		}
	}

	private void PublishState()
	{
		WorkflowLiveState state;
		bool changed;

		lock (_gate)
		{
			state = ComputeState();
			changed = !state.Equals(_published);
			_published = state;
		}

		if (changed)
		{
			StateChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	// Called under the lock, or before the service is shared.
	private WorkflowLiveState ComputeState()
	{
		WorkflowLiveMode mode;
		TimeSpan? interval = null;

		if (_signInRequired)
		{
			mode = WorkflowLiveMode.SignInRequired;
		}
		else if (_current is not { } session)
		{
			mode = WorkflowLiveMode.Idle;
		}
		else
		{
			Plan plan = Decide(session);
			mode = plan.Mode;
			interval = plan.Interval;

			if (plan.Kind == PlanKind.Push)
			{
				if (session.StreamUp)
				{
					mode = WorkflowLiveMode.Live;
				}
				else if (session.StreamFailed)
				{
					mode = WorkflowLiveMode.Reconnecting;
					interval = _defaultInterval;
				}
				else
				{
					mode = WorkflowLiveMode.Connecting;
				}
			}
		}

		return new WorkflowLiveState
		{
			Mode = mode,
			Choice = _choice,
			PushAvailable = PushUsable,
			PollingInterval = interval,
			DefaultInterval = _defaultInterval,
		};
	}
}
