// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;
using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Workflow.Ui.Components;

public partial class InstanceDetailView
{
	/// <summary>Shows a step in the step panel, reading the events that hold its payloads when they have not been read.</summary>
	/// <param name="stepId">The node's id, or <see langword="null"/> to show none.</param>
	private async Task SelectStepAsync(long? stepId)
	{
		int version = _instanceVersion;
		_selectedStepId = stepId;
		_stepNode = null;
		_stepError = null;
		_stepLoading = false;

		if (stepId is not { } id || _graph is null || _selectedExecutionId is not { } executionId)
		{
			return;
		}

		if (_graph.Nodes.FirstOrDefault(node => node.Id == id) is not { } summary)
		{
			_stepError = "This execution has no such step.";
			return;
		}

		List<long> unread =
		[
			.. new[] { summary.SequenceNumber, summary.OutcomeSequenceNumber }
				.OfType<long>()
				.Distinct()
				.Where(number => !_fullEvents.ContainsKey(number)),
		];

		if (unread.Count > 0)
		{
			_stepNode = summary;
			_stepLoading = true;
			StateHasChanged();

			foreach (long sequenceNumber in unread)
			{
				ApiResponse<WorkflowHistoryEventResponse>? response = await WorkflowApiCall
					.TrySendAsync(
						() => WorkflowApiClient.GetWorkflowHistoryEventAsync(_taskHub, InstanceId, executionId, sequenceNumber, _cancellationToken),
						_cancellationToken)
					.ConfigureAwait(true);

				if (IsStale(version) || _selectedStepId != id || !string.Equals(executionId, _selectedExecutionId, StringComparison.Ordinal))
				{
					return;
				}

				if (response is not { IsSuccessStatusCode: true, Content: not null })
				{
					_stepError = WorkflowApiCall.DescribeFailure("load step details", response);
					_stepLoading = false;
					return;
				}

				_fullEvents[sequenceNumber] = response.Content;
			}

			_stepLoading = false;
		}

		_stepNode = DetailedNode(id);
	}

	// The graph again, with the events read in full in place of their summaries.
	private RunGraphNode? DetailedNode(long id)
	{
		if (_history is null)
		{
			return null;
		}

		WorkflowInstanceResponse? execution = SelectedExecution;
		RunGraph graph = RunGraphBuilder.Build(
			[.. _history.Select(row => _fullEvents.GetValueOrDefault(row.SequenceNumber, row))],
			execution?.Status,
			NextExecution?.ExecutionId);
		RunGraphNode? node = graph.Nodes.FirstOrDefault(candidate => candidate.Id == id);

		// What the step queue says is not in history, so the state is the one the shown graph has.
		if (node is not null && _graph?.Nodes.FirstOrDefault(candidate => candidate.Id == id) is { } drawn)
		{
			node = node with { State = drawn.State };
		}

		// The start and end nodes stand for the execution, so its own record fills what history does not say.
		return node switch
		{
			{ Id: RunGraph.START_NODE_ID } => node with { Input = node.Input ?? execution?.Input },
			{ Id: RunGraph.END_NODE_ID } => node with { Output = node.Output ?? execution?.Output },
			_ => node,
		};
	}

	private Task RetryStepAsync() => SelectStepAsync(_selectedStepId);

	// The selection lives in the address, so a reload or a shared link keeps it; the address change then applies it.
	private void SelectStep(long? stepId)
		=> Navigation.NavigateTo(Navigation.GetUriWithQueryParameter(STEP_PARAMETER, stepId), replace: true);

	private void CloseStep() => SelectStep(null);

	/// <summary>Opens a different execution chosen from the picker, e.g. a prior generation before a <c>ContinueAsNew</c>.</summary>
	/// <param name="executionId">The newly selected execution id.</param>
	private void OnExecutionSelected(string? executionId)
	{
		if (executionId is not null)
		{
			Navigation.NavigateTo(
				ExecutionAddress(string.Equals(executionId, _instance?.ExecutionId, StringComparison.Ordinal) ? null : executionId),
				replace: true);
		}
	}

	// This page showing another execution, with no step selected; null is the current execution.
	private string ExecutionAddress(string? executionId) => Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>(StringComparer.Ordinal)
	{
		[EXECUTION_PARAMETER] = executionId,
		[STEP_PARAMETER] = null,
	});

	private string? NextExecutionAddress() => NextExecution?.ExecutionId is { } id ? ExecutionAddress(id) : null;

	private string? TargetAddress()
		=> _stepNode is { Kind: RunGraphNodeKind.SubWorkflow, TargetInstanceId: { } target }
			? Links.Instance(target)
			: null;

	// What a click on the link to the child records, taken as the link is drawn: the page may show the child by the time the
	// click is handled. A target whose address is the filtered list has no page that would answer.
	private EventCallback<MouseEventArgs> TargetOpened()
	{
		if (_stepNode is not { Kind: RunGraphNodeKind.SubWorkflow, TargetInstanceId: { } target } node
			|| Links.Instance(target).Contains('?', StringComparison.Ordinal))
		{
			return default;
		}

		string taskHub = _taskHub;
		string from = InstanceId;
		TrailEntry child = new(target, node.Name, ExecutionId: null);

		return EventCallback.Factory.Create<MouseEventArgs>(this, () => Trail.Opened(taskHub, from, [], child));
	}

	private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = InvokeAsync(ApplyAddressAsync);

	// Applies what the address says about the execution and the step.
	private async Task ApplyAddressAsync()
	{
		// Leaving the page changes the address too.
		if (_disposed || !string.Equals(WorkflowAddress.PathOf(Navigation.Uri), _pagePath, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		// Also while there is nothing to show: the address may name another execution all the same.
		TellTrail();

		if (_instance is null || _purged)
		{
			return;
		}

		string? executionId = ResolveExecutionId(WorkflowAddress.QueryValue(Navigation.Uri, EXECUTION_PARAMETER));
		long? stepId = ParseStep(WorkflowAddress.QueryValue(Navigation.Uri, STEP_PARAMETER));

		if (!string.Equals(executionId, _selectedExecutionId, StringComparison.Ordinal))
		{
			ClearRun();
			_selectedExecutionId = executionId;
			StateHasChanged();

			if (executionId is not null)
			{
				await ShowRunAsync(executionId, stepId).ConfigureAwait(true);
			}
		}
		else if (stepId != _selectedStepId)
		{
			await SelectStepAsync(stepId).ConfigureAwait(true);
		}

		StateHasChanged();
	}

	// A crumb leads where the Back button of the browser would, so the trail hears of the execution the address names each
	// time it changes. Telling it the same again, as a change of the tab or the step does, changes nothing.
	private void TellTrail() => Trail.Arrived(_taskHub, InstanceId, WorkflowAddress.QueryValue(Navigation.Uri, EXECUTION_PARAMETER));

	private void OnTrailChanged(object? sender, EventArgs e)
		=> _ = InvokeAsync(() =>
		{
			if (!_disposed)
			{
				StateHasChanged();
			}
		});

	// An execution the address names is shown when the instance has it; otherwise the current one is.
	private string? ResolveExecutionId(string? requested)
		=> requested is not null && (_executions?.Any(execution => string.Equals(execution.ExecutionId, requested, StringComparison.Ordinal)) ?? true)
			? requested
			: _instance?.ExecutionId;

	private static long? ParseStep(string? value)
		=> long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id) ? id : null;

	private IReadOnlyList<RunGraphNode> StepAttempts()
		=> _stepNode is { } node && _graph is { } graph ? graph.AttemptsOf(node.Id) : [];

	// The API runs again from the record that scheduled a task, in the current execution of a finished instance, and its
	// preview needs the read permission besides control.
	private bool CanRerunFrom(RunGraphNode? node)
		=> _supportsRerun
			&& _canRead
			&& _canControl
			&& node is
			{
				SequenceNumber: not null,
				Kind: RunGraphNodeKind.Step or RunGraphNodeKind.SubWorkflow or RunGraphNodeKind.EntityCall or RunGraphNodeKind.Approval,
			}
			&& _instance is { Status: "Completed" or "Failed" or "Terminated", ExecutionId: { } current }
			&& string.Equals(current, _selectedExecutionId, StringComparison.Ordinal);

	private EventCallback RerunCallback()
		=> CanRerunFrom(_stepNode) ? EventCallback.Factory.Create(this, ConfirmRerunAsync) : default;

	/// <summary>
	/// Reads what running again from the selected step would do, confirms it with the operator and only then asks for it.
	/// </summary>
	private async Task ConfirmRerunAsync()
	{
		// The button of the step panel can be pressed again before it shows as disabled.
		if (_actionInFlight || _confirming || Awaiting || _stepNode is not { SequenceNumber: { } sequenceNumber } node || _selectedExecutionId is not { } executionId)
		{
			return;
		}

		string instanceId = InstanceId;
		int version = _instanceVersion;
		_actionInFlight = true;
		_actionMessage = null;
		_actionError = null;

		ApiResponse<RerunPreviewResponse>? preview = await WorkflowApiCall
			.TrySendAsync(
				() => WorkflowApiClient.PreviewRerunWorkflowAsync(_taskHub, instanceId, executionId, sequenceNumber, _cancellationToken),
				_cancellationToken)
			.ConfigureAwait(true);

		// The page may have been left, or moved on, while the preview was read.
		if (IsStale(version))
		{
			return;
		}

		await EndActionAsync().ConfigureAwait(true);

		if (IsStale(version))
		{
			return;
		}

		if (preview is not { IsSuccessStatusCode: true, Content: { } plan })
		{
			_actionError = WorkflowApiCall.DescribeRefusal("preview the re-run", preview);
			return;
		}

		OverlayParameters parameters = new OverlayParameters()
			.Add(nameof(RerunDialog.Preview), plan)
			.Add(nameof(RerunDialog.StepTitle), RunGraphText.Title(node));

		_confirming = true;
		OverlayResult dialogResult = await Overlays.ShowDialogAsync<RerunDialog>("Re-run from here", parameters, OpenOptions()).ConfigureAwait(true);
		_confirming = false;

		if (dialogResult.Cancelled || IsStale(version))
		{
			return;
		}

		RerunWorkflowRequest request = new()
		{
			ExpectedExecutionId = executionId,
			SequenceNumber = sequenceNumber,
			Reason = dialogResult.Data as string is { Length: > 0 } typed ? typed : "Re-run from the UI.",
		};

		await RunActionAsync(
			() => WorkflowApiClient.RerunWorkflowAsync(_taskHub, instanceId, request, _cancellationToken),
			RERUN_REQUESTED,
			"request the re-run",
			withReason: true,
			newExecutionFrom: executionId).ConfigureAwait(true);
	}
}
