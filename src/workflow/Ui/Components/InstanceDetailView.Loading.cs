// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;
using GoldBull.Workflow.Ui.Live;
using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui.Components;

public partial class InstanceDetailView
{
	/// <summary>
	/// Loads the instance, its executions and the history of the execution the address names, the current one by
	/// default. Called for the first load and again after an action, when a failure leaves what is already shown in
	/// place rather than replacing the page with it.
	/// </summary>
	private async Task LoadInstanceAsync()
	{
		int version = _instanceVersion;
		ApiResponse<WorkflowInstanceResponse>? instanceResponse = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.GetWorkflowAsync(_taskHub, InstanceId, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		if (instanceResponse is not { IsSuccessStatusCode: true, Content: not null })
		{
			if (_instance is null)
			{
				_error = WorkflowApiCall.DescribeFailure("load workflow", instanceResponse);
			}
			else
			{
				_refreshError = WorkflowApiCall.DescribeFailure("refresh workflow", instanceResponse);
			}

			return;
		}

		await ShowInstanceAsync(instanceResponse.Content).ConfigureAwait(true);
	}

	// Takes over what a read of the instance says, then reads its executions and the run of the one shown.
	private async Task ShowInstanceAsync(WorkflowInstanceResponse instance)
	{
		int version = _instanceVersion;
		WorkflowInstanceResponse? shown = _instance;
		_instance = instance;
		Trail.SetName(_taskHub, InstanceId, instance.Name);

		// A selection belongs to its execution: the one that took over has other steps under the same numbers. This holds
		// for every way a read arrives, the live one and the one after an action.
		if (shown is not null
			&& _selectedStepId is not null
			&& WorkflowAddress.QueryValue(Navigation.Uri, EXECUTION_PARAMETER) is null
			&& !string.Equals(shown.ExecutionId, instance.ExecutionId, StringComparison.Ordinal))
		{
			CloseStep();
		}

		// Another execution is current: what was awaited has arrived.
		if (shown is not null && !string.Equals(shown.ExecutionId, instance.ExecutionId, StringComparison.Ordinal))
		{
			_awaitNotice = null;
		}

		if (_awaitedFrom is not null && !string.Equals(instance.ExecutionId, _awaitedFrom, StringComparison.Ordinal))
		{
			if (string.Equals(_actionMessage, _awaitedMessage, StringComparison.Ordinal))
			{
				_actionMessage = NEW_EXECUTION_SHOWN;
			}

			StopAwaiting();
		}

		ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>? executionsResponse = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.ListWorkflowExecutionsAsync(_taskHub, InstanceId, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		if (executionsResponse is { IsSuccessStatusCode: true, Content: not null })
		{
			_executions = executionsResponse.Content;
		}

		string? executionId = ResolveExecutionId(WorkflowAddress.QueryValue(Navigation.Uri, EXECUTION_PARAMETER));
		if (!string.Equals(executionId, _selectedExecutionId, StringComparison.Ordinal))
		{
			ClearRun();
			_selectedExecutionId = executionId;
		}

		await ReadPendingAsync().ConfigureAwait(true);

		if (executionId is null || IsStale(version))
		{
			return;
		}

		await ShowRunAsync(executionId, ParseStep(WorkflowAddress.QueryValue(Navigation.Uri, STEP_PARAMETER))).ConfigureAwait(true);
	}

	// The history of an execution, then the step the address names and where the scheduled steps are. Each part belongs to
	// the instance the page had when it started.
	private async Task ShowRunAsync(string executionId, long? stepId)
	{
		int version = _instanceVersion;
		await LoadHistoryAsync(executionId).ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		await SelectStepAsync(stepId).ConfigureAwait(true);

		if (!IsStale(version))
		{
			await ReadStepStatesAsync().ConfigureAwait(true);
		}
	}

	// What the current execution waits for. A reload that fails leaves what was read before.
	private async Task ReadPendingAsync()
	{
		if (_disposed || !ShowsPending)
		{
			return;
		}

		int version = _instanceVersion;
		ApiResponse<WorkflowPendingResponse>? response = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.GetWorkflowPendingAsync(_taskHub, InstanceId, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		if (response is { IsSuccessStatusCode: true, Content: { } pending })
		{
			_pending = pending;
			_pendingError = null;
		}
		else if (_pending is null)
		{
			_pendingError = WorkflowApiCall.DescribeFailure("load what the instance waits for", response);
		}
		else
		{
			_refreshError = WorkflowApiCall.DescribeFailure("refresh what the instance waits for", response);
		}
	}

	// One look at an instance that can still change. A resync or a change reads everything the page may have missed, and the
	// history only after what it holds. A timer reads the instance alone and goes on only when it moved, so that a short
	// interval costs one cheap read; the step queue is asked either way.
	private async Task RefreshAsync(WorkflowLiveRefreshReason reason, CancellationToken cancellationToken)
	{
		if (_disposed || _instance is not { } shown)
		{
			return;
		}

		if (_actionInFlight)
		{
			// Read once the action is over.
			_refreshSkipped = true;
			return;
		}

		try
		{
			ApiResponse<WorkflowInstanceResponse>? response = await WorkflowApiCall
				.TrySendAsync(() => WorkflowApiClient.GetWorkflowAsync(_taskHub, InstanceId, cancellationToken), cancellationToken)
				.ConfigureAwait(true);

			// Something else may have read the instance meanwhile.
			if (_disposed || !ReferenceEquals(_instance, shown))
			{
				return;
			}

			if (response is not { IsSuccessStatusCode: true, Content: { } current })
			{
				_refreshError = WorkflowApiCall.DescribeFailure("refresh workflow", response);
				return;
			}

			_refreshError = null;
			if (reason == WorkflowLiveRefreshReason.Poll && !_historyStale && !HasMovedOn(shown, current))
			{
				await ReadStepStatesAsync().ConfigureAwait(true);
				return;
			}

			await ShowInstanceAsync(current).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (_disposed || cancellationToken.IsCancellationRequested)
		{
			// The page was left while it was refreshing.
		}
	}

	private static bool HasMovedOn(WorkflowInstanceResponse shown, WorkflowInstanceResponse current)
		=> current.LastUpdatedTime != shown.LastUpdatedTime
			|| !string.Equals(current.Status, shown.Status, StringComparison.Ordinal)
			|| !string.Equals(current.ExecutionId, shown.ExecutionId, StringComparison.Ordinal);

	// Asks which scheduled steps wait for a worker and which run. Without such a step there is nothing to ask about.
	private async Task ReadStepStatesAsync()
	{
		if (_disposed
			|| !PollsStepStates
			|| _historyGraph?.Nodes.Any(node => node is { Kind: RunGraphNodeKind.Step, State: RunGraphNodeState.Scheduled }) != true)
		{
			ShowStepStates(null);
			return;
		}

		int version = _instanceVersion;
		string? executionId = _selectedExecutionId;
		ApiResponse<WorkflowPendingStepsResponse>? response = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.GetWorkflowPendingStepsAsync(_taskHub, InstanceId, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version) || !string.Equals(executionId, _selectedExecutionId, StringComparison.Ordinal))
		{
			return;
		}

		if (response is { IsSuccessStatusCode: true, Content: { } pending })
		{
			// A null list means this hub cannot tell, which asking again does not change.
			_stepStatesUnavailable = pending.Steps is null;
			ShowStepStates(pending.Steps);
		}
		else
		{
			// Better scheduled than a state that may no longer hold.
			ShowStepStates(null);
		}
	}

	// A graph that would say the same is left in place, so the drawing is not built again.
	private void ShowStepStates(IReadOnlyList<WorkflowPendingStepResponse>? steps)
	{
		_stepStates = steps;
		if (_historyGraph is null || _graph is null)
		{
			return;
		}

		RunGraph graph = RunGraphStepStates.Apply(_historyGraph, steps);
		if (graph.Nodes.SequenceEqual(_graph.Nodes))
		{
			return;
		}

		_graph = graph;
		if (_stepNode is { } selected && graph.Nodes.FirstOrDefault(node => node.Id == selected.Id) is { } updated)
		{
			_stepNode = selected with { State = updated.State };
		}
	}

	/// <summary>
	/// Loads the given execution's history, as a summary: the payloads of the selected step are read on their own.
	/// </summary>
	/// <param name="executionId">The execution to load history for - the current one by default, or one chosen from the execution picker.</param>
	private async Task LoadHistoryAsync(string executionId)
	{
		// Where the API pages a history, what the page holds is kept and only what follows it is read. A history is only
		// ever added to, and what is held is of the selected execution: choosing another one clears it.
		IReadOnlyList<WorkflowHistoryEventResponse>? held = _supportsHistoryPages ? _history : null;
		long? after = held is { Count: > 0 } ? held[^1].SequenceNumber : null;

		// Taken before the first await: the source is disposed with the page, and a read after that must not ask it again.
		CancellationToken cancellationToken = _cancellationToken;
		int version = _instanceVersion;

		(IReadOnlyList<WorkflowHistoryEventResponse>? events, string? failure) = await HistoryPages
			.ReadSummaryAsync(
				WorkflowApiClient,
				_taskHub,
				InstanceId,
				executionId,
				_supportsHistoryPages,
				after,
				_history is null ? "load history" : "refresh history",
				_cancellationToken)
			.ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		if (events is not null && held is not null && after is not null)
		{
			IReadOnlyList<WorkflowHistoryEventResponse>? joined = HistoryDelta.TryAppend(held, events);

			if (joined is null)
			{
				// A gap or a repeat: what is held cannot be trusted, so everything is read again.
				(events, failure) = await HistoryPages
					.ReadSummaryAsync(
						WorkflowApiClient,
						_taskHub,
						InstanceId,
						executionId,
						_supportsHistoryPages,
						null,
						"refresh history",
						cancellationToken)
					.ConfigureAwait(true);
			}
			else
			{
				events = joined;
			}
		}

		// Another execution may have been chosen while this one was being read.
		if (IsStale(version) || !string.Equals(executionId, _selectedExecutionId, StringComparison.Ordinal))
		{
			return;
		}

		_historyStale = events is null;

		if (events is not null)
		{
			bool grew = !ReferenceEquals(events, _history);
			_history = events;
			_historyError = null;

			if (grew || _graph is null || _builtFrom != BuiltFrom())
			{
				BuildRun();
			}
		}
		else if (_history is not null)
		{
			// A reload that fails leaves the run as it was read before.
			_refreshError = failure;
		}
		else
		{
			// An empty history and one that could not be read must not look alike.
			_historyGraph = null;
			_graph = null;
			_previews = null;
			_historyError = failure;
		}
	}

	private (string? Status, string? NextExecutionId, DateTimeOffset? Updated) BuiltFrom()
		=> (SelectedExecution?.Status, NextExecution?.ExecutionId, SelectedExecution?.LastUpdatedTime);

	private void BuildRun()
	{
		if (_history is null)
		{
			return;
		}

		WorkflowInstanceResponse? execution = SelectedExecution;
		WorkflowInstanceResponse? next = NextExecution;
		_builtFrom = BuiltFrom();
		_earlierExecutionIds = ExecutionLineage.EarlierExecutionIds(_history);
		_historyGraph = RunGraphBuilder.Build(_history, execution?.Status, next?.ExecutionId);
		_graph = RunGraphStepStates.Apply(_historyGraph, _stepStates);

		// A continued-as-new node shows the next execution's input where an end node shows this one's output.
		bool continued = _historyGraph.Nodes[^1].Kind == RunGraphNodeKind.ContinuedAsNew;
		_previews = RunGraphPreviews.Build(_historyGraph, _history, execution?.Input, continued ? next?.Input : execution?.Output);
	}

	private void ClearRun()
	{
		_history = null;
		_builtFrom = null;
		_historyError = null;
		_historyStale = false;
		_historyGraph = null;
		_graph = null;
		_stepStates = null;
		_previews = null;
		_earlierExecutionIds = [];
		_fullEvents.Clear();
		_selectedStepId = null;
		_stepNode = null;
		_stepError = null;
		_stepLoading = false;
		_historyRows = HISTORY_ROWS;
	}
}
