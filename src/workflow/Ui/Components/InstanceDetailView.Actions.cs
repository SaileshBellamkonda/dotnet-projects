// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;
using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

public partial class InstanceDetailView
{
	private static bool CanTerminate(string status) => TerminableStatuses.Contains(status);

	private static bool CanSuspend(string status) => string.Equals(status, "Running", StringComparison.Ordinal);

	private static bool CanResume(string status) => string.Equals(status, "Suspended", StringComparison.Ordinal);

	private static bool CanRewind(string status) => string.Equals(status, "Failed", StringComparison.Ordinal);

	// Restarting creates an instance and acts on this one, so both policies are needed. The API refuses a sub-workflow
	// and an entity, which is not offered here either.
	private bool CanRestart(WorkflowInstanceResponse instance)
		=> _supportsRestart
			&& _canControl
			&& _canCreate
			&& WorkflowStatusText.IsTerminal(instance.Status)
			&& instance.ParentInstanceId is null
			&& !instance.InstanceId.StartsWith('@');

	/// <summary>Confirms a restart, asks for it and opens the new instance.</summary>
	private async Task ConfirmRestartAsync()
	{
		// A button that is disabled can still be pressed once before the page shows it so.
		if (_actionInFlight || _confirming || _instance is not { } instance)
		{
			return;
		}

		string instanceId = InstanceId;
		int version = _instanceVersion;
		OverlayParameters parameters = new OverlayParameters().Add(nameof(RestartDialog.InstanceId), instanceId);

		if (instance.Input is { } currentInput)
		{
			parameters.Add(nameof(RestartDialog.CurrentInput), currentInput);
		}

		_confirming = true;
		OverlayResult dialogResult = await Overlays.ShowDialogAsync<RestartDialog>("Restart workflow", parameters, OpenOptions()).ConfigureAwait(true);
		_confirming = false;

		if (IsStale(version) || dialogResult.Cancelled || dialogResult.Data is not RestartWorkflowRequest request)
		{
			return;
		}

		_actionInFlight = true;
		_actionMessage = null;
		_actionError = null;

		ApiResponse<StartWorkflowResponse>? response = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.RestartWorkflowAsync(_taskHub, instanceId, request, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		if (response is { IsSuccessStatusCode: true, Content: { } started })
		{
			// The page moves to the new instance: nothing is read for this one.
			_refreshSkipped = false;
			_actionInFlight = false;
			Navigation.NavigateTo(Links.Instance(started.InstanceId));
		}
		else
		{
			_actionError = WorkflowApiCall.DescribeRefusal("restart the workflow", response);
			await EndActionAsync().ConfigureAwait(true);
		}
	}

	// The cancel button is the one way out that a dialog shows, and a long one scrolls inside itself.
	private static OverlayOptions OpenOptions() => new() { ShowCloseButton = false, ScrollableBody = true };

	/// <summary>
	/// Gets whether the instance has finished. <c>ContinuedAsNew</c> has not: the instance carries on under a new
	/// execution.
	/// </summary>
	private static bool CanPurge(string status) => !CanTerminate(status) && !string.Equals(status, "ContinuedAsNew", StringComparison.Ordinal);

	/// <summary>Confirms with the operator before terminating, since this interrupts a running instance immediately and cannot be undone.</summary>
	private Task ConfirmTerminateAsync() => ConfirmAndRunAsync(
		"Terminate workflow",
		"This terminates the workflow immediately. It cannot be resumed.",
		"Terminate",
		UiTone.Error,
		"Terminated from the UI.",
		TerminateAsync);

	/// <summary>Confirms with the operator before suspending, since this pauses a running instance's dispatch.</summary>
	private Task ConfirmSuspendAsync() => ConfirmAndRunAsync(
		"Suspend workflow",
		"This suspends the workflow. It will stop being dispatched until resumed.",
		"Suspend",
		UiTone.Warning,
		"Suspended from the UI.",
		SuspendAsync);

	/// <summary>Confirms with the operator before resuming.</summary>
	private Task ConfirmResumeAsync() => ConfirmAndRunAsync(
		"Resume workflow",
		"This resumes the workflow's dispatch.",
		"Resume",
		UiTone.Success,
		"Resumed from the UI.",
		ResumeAsync);

	/// <summary>Confirms with the operator before rewinding, since this starts a new execution from the failed instance's history.</summary>
	private Task ConfirmRewindAsync() => Awaiting
		? Task.CompletedTask
		: ConfirmAndRunAsync(
			"Rewind workflow",
			"This starts a new execution from this instance's history, so it can be retried.",
			"Rewind",
			UiTone.Warning,
			"Rewound from the UI.",
			RewindAsync);

	/// <summary>Shows a <see cref="ConfirmDialog"/> collecting an optional reason, then runs <paramref name="action"/> with it unless the operator cancels.</summary>
	/// <param name="title">The dialog's title.</param>
	/// <param name="message">The confirmation message shown in the dialog body.</param>
	/// <param name="confirmText">The confirm button's label.</param>
	/// <param name="confirmTone">The confirm button's tone.</param>
	/// <param name="defaultReason">The reason recorded when the operator confirms without typing one.</param>
	/// <param name="action">The control action to run with the resolved reason.</param>
	private async Task ConfirmAndRunAsync(string title, string message, string confirmText, UiTone confirmTone, string defaultReason, Func<string, Task> action)
	{
		if (_actionInFlight || _confirming)
		{
			return;
		}

		int version = _instanceVersion;
		_confirming = true;
		(bool confirmed, string typed) = await ConfirmDialog.AskAsync(Overlays, title, message, confirmText, confirmTone, showReasonField: true).ConfigureAwait(true);
		_confirming = false;

		if (!confirmed || IsStale(version))
		{
			return;
		}

		string reason = typed.Length > 0 ? typed : defaultReason;
		await action(reason).ConfigureAwait(true);
	}

	private Task TerminateAsync(string reason) => RunActionAsync(
		() => WorkflowApiClient.TerminateWorkflowAsync(_taskHub, InstanceId, new ControlRequest { Reason = reason }, _cancellationToken),
		"Termination requested.",
		"terminate workflow");

	private Task SuspendAsync(string reason) => RunActionAsync(
		() => WorkflowApiClient.SuspendWorkflowAsync(_taskHub, InstanceId, new ControlRequest { Reason = reason }, _cancellationToken),
		"Suspension requested.",
		"suspend workflow");

	private Task ResumeAsync(string reason) => RunActionAsync(
		() => WorkflowApiClient.ResumeWorkflowAsync(_taskHub, InstanceId, new ControlRequest { Reason = reason }, _cancellationToken),
		"Resume requested.",
		"resume workflow");

	private Task RewindAsync(string reason) => RunActionAsync(
		() => WorkflowApiClient.RewindWorkflowAsync(_taskHub, InstanceId, new ControlRequest { Reason = reason }, _cancellationToken),
		"Rewind requested.",
		"rewind workflow",
		newExecutionFrom: _instance?.ExecutionId);

	/// <summary>Sends a control request, reports how it went and, once accepted, reloads what the page shows.</summary>
	/// <param name="action">The client call to make.</param>
	/// <param name="successMessage">The message shown when the API accepts it.</param>
	/// <param name="failureAction">What was being attempted, for the failure message.</param>
	/// <param name="withReason">Whether the failure message goes on with the reason the API gave.</param>
	/// <param name="newExecutionFrom">The execution the request was made for when it starts a new one, which the page then awaits; otherwise <see langword="null"/>.</param>
	private async Task RunActionAsync(Func<Task<ApiResponse<string>>> action, string successMessage, string failureAction, bool withReason = false, string? newExecutionFrom = null)
	{
		int version = _instanceVersion;
		_actionInFlight = true;
		_actionMessage = null;
		_actionError = null;
		_refreshError = null;

		ApiResponse<string>? response = await WorkflowApiCall.TrySendAsync(action, _cancellationToken).ConfigureAwait(true);

		// How the action went is not news about the instance shown now.
		if (IsStale(version))
		{
			return;
		}

		if (response is { IsSuccessStatusCode: true })
		{
			_actionMessage = successMessage;

			// Set before the reload: the read that follows may already show the new execution, which ends the wait.
			if (newExecutionFrom is not null)
			{
				AwaitExecutionAfter(newExecutionFrom, successMessage);
			}

			await LoadInstanceAsync().ConfigureAwait(true);
		}
		else
		{
			_actionError = withReason
				? WorkflowApiCall.DescribeRefusal(failureAction, response)
				: WorkflowApiCall.DescribeFailure(failureAction, response);
		}

		if (!IsStale(version))
		{
			await EndActionAsync().ConfigureAwait(true);
		}
	}

	// Ends an action. A change the live service reported while it ran was not read then, and is not said again, so it is
	// read now.
	private async Task EndActionAsync()
	{
		_actionInFlight = false;

		if (_refreshSkipped)
		{
			_refreshSkipped = false;
			await RefreshAsync(WorkflowLiveRefreshReason.Resync, _cancellationToken).ConfigureAwait(true);
		}
	}

	// A rewind and a re-run are only queued when accepted, so the instance still reads as finished. The page follows it until
	// another execution is current, and not for ever: a worker can refuse a request without saying so.
	private void AwaitExecutionAfter(string executionId, string requestedMessage)
	{
		StopAwaiting();
		_awaitNotice = null;
		_awaitedFrom = executionId;
		_awaitedMessage = requestedMessage;
		_awaitLimit = CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken);

		// An address that names the execution acted on would keep the page on it, also once the new one is current.
		if (WorkflowAddress.QueryValue(Navigation.Uri, EXECUTION_PARAMETER) is not null)
		{
			Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(EXECUTION_PARAMETER, (string?)null), replace: true);
		}

		_ = EndWaitAsync(_awaitLimit.Token);
	}

	private async Task EndWaitAsync(CancellationToken cancellationToken)
	{
		try
		{
			await Task.Delay(NewExecutionWait, Clock, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// Another execution arrived, the page moved on or it was left.
			return;
		}

		await InvokeAsync(async () =>
		{
			if (_disposed || cancellationToken.IsCancellationRequested)
			{
				return;
			}

			// With live updates off, or a tab hidden all along, nothing was read since the request: read before saying that
			// nothing came of it. A new execution ends the wait, which cancels the token.
			await RefreshAsync(WorkflowLiveRefreshReason.Resync, _cancellationToken).ConfigureAwait(true);

			if (_disposed)
			{
				return;
			}

			if (!cancellationToken.IsCancellationRequested)
			{
				// What the request said is not true any longer: nothing came of it so far.
				if (string.Equals(_actionMessage, _awaitedMessage, StringComparison.Ordinal))
				{
					_actionMessage = null;
				}

				_awaitNotice = NO_NEW_EXECUTION;
				StopAwaiting();
			}

			StateHasChanged();
		}).ConfigureAwait(false);
	}

	private void StopAwaiting()
	{
		_awaitedFrom = null;
		_awaitedMessage = null;
		_awaitLimit?.Cancel();
		_awaitLimit?.Dispose();
		_awaitLimit = null;
	}

	private async Task RaiseEventAsync()
	{
		if (_actionInFlight || string.IsNullOrWhiteSpace(_raiseEventName))
		{
			return;
		}

		string eventName = _raiseEventName;
		_actionMessage = null;
		_actionError = null;

		JsonElement? input = null;

		if (!string.IsNullOrWhiteSpace(_raiseEventPayload))
		{
			try
			{
				using JsonDocument document = JsonDocument.Parse(_raiseEventPayload);
				input = document.RootElement.Clone();
			}
			catch (JsonException)
			{
				_actionError = "The payload is not valid JSON.";
				return;
			}
		}

		await RunActionAsync(
			() => WorkflowApiClient.RaiseWorkflowEventAsync(_taskHub, InstanceId, eventName, input, _cancellationToken),
			$"Event '{eventName}' raised.",
			"raise event").ConfigureAwait(true);
	}

	/// <summary>Confirms with the operator before purging, since the instance and its history cannot be brought back.</summary>
	private async Task ConfirmPurgeAsync()
	{
		if (_actionInFlight || _confirming)
		{
			return;
		}

		int version = _instanceVersion;
		_confirming = true;
		(bool confirmed, _) = await ConfirmDialog.AskAsync(
			Overlays,
			"Purge workflow",
			"This permanently deletes this instance and its history. This cannot be undone.",
			"Purge",
			UiTone.Error).ConfigureAwait(true);
		_confirming = false;

		if (!confirmed || IsStale(version))
		{
			return;
		}

		await PurgeAsync().ConfigureAwait(true);
	}

	private async Task PurgeAsync()
	{
		int version = _instanceVersion;
		_actionInFlight = true;
		_actionMessage = null;
		_actionError = null;
		_refreshError = null;

		ApiResponse<PurgeResponse>? response = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.PurgeWorkflowAsync(_taskHub, InstanceId, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		// Not followed by a reload: there is nothing left to load.
		if (response is { IsSuccessStatusCode: true, Content: not null })
		{
			_purged = true;
			_refreshSkipped = false;
			_actionInFlight = false;
			StopAwaiting();
			_actionMessage = $"Purged {response.Content.DeletedInstanceCount} instance(s).";
		}
		else
		{
			_actionError = WorkflowApiCall.DescribeFailure("purge workflow", response);
			await EndActionAsync().ConfigureAwait(true);
		}
	}
}
