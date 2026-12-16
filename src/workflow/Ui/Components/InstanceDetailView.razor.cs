// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;
using GoldBull.Workflow.Ui.Live;
using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>One instance: its summary, the actions allowed on it and the run of the selected execution.</summary>
[SuppressMessage("Design", "CA1063:Implement IDisposable Correctly", Justification = "A component holds managed resources only and has no finalizer; the renderer disposes it.")]
[SuppressMessage("Usage", "CA1816:Dispose methods should call SuppressFinalize", Justification = "A component holds managed resources only and has no finalizer; the renderer disposes it.")]
public partial class InstanceDetailView
{
	private const string EXECUTION_PARAMETER = WorkflowHubUrls.EXECUTION_PARAMETER;
	private const string STEP_PARAMETER = "step";

	// A rewind and a re-run are only queued when the API accepts them, and a worker can refuse one without saying so, so the
	// page follows a finished instance for the new execution no longer than this.
	private static readonly TimeSpan NewExecutionWait = TimeSpan.FromMinutes(2);

	// A run that retried many times has many failed attempts; the last ones are the ones that count.
	private const int FAILED_STEPS_LISTED = 5;

	// A long history would make a long page, so its table grows by this many rows at a time.
	private const int HISTORY_ROWS = 100;

	// Accepted is not applied, and a refusal by the worker reaches no caller, so the message says where to look.
	private const string RERUN_REQUESTED = "Re-run requested, not yet applied. Once a worker applies it, the instance gets a new execution, listed under Execution; this page follows the instance for two minutes and shows it once it exists. A worker can still refuse the request, which leaves the instance as it is and is written only to the worker's log.";

	// The wait for a new execution ends with one of these, whichever message the request left.
	private const string NEW_EXECUTION_SHOWN = "The new execution is shown.";
	private const string NO_NEW_EXECUTION = "No new execution has appeared yet. A worker may be busy or may have refused the request, which is written only to its log. Refresh reads the instance again.";

	/// <summary>The statuses a termination request can still apply to.</summary>
	private static readonly HashSet<string> TerminableStatuses = new(StringComparer.Ordinal) { "Running", "Pending", "Suspended" };

	private readonly CancellationTokenSource _cancellationTokenSource = new();
	private readonly CancellationToken _cancellationToken;
	private readonly string _id = $"wf-detail-{Guid.NewGuid():N}";

	// Events of the selected execution that have been read in full. History is only ever added to, so they stay good.
	private readonly Dictionary<long, WorkflowHistoryEventResponse> _fullEvents = [];

	// The graph as history has it; _graph adds what the step queue says.
	private RunGraph? _historyGraph;
	private IReadOnlyList<WorkflowPendingStepResponse>? _stepStates;
	private bool _stepStatesUnavailable;
	private bool _historyStale;

	// What the graph was last built from besides the events: a run whose history did not grow and whose status did not move
	// is not drawn again.
	private (string? Status, string? NextExecutionId, DateTimeOffset? Updated)? _builtFrom;

	// The live service's subscription to this instance, which exists only while the page is interactive and the instance can
	// still change.
	private IDisposable? _following;
	private bool _refreshing;
	private bool _canRead;
	private bool _supportsRerun;
	private bool _supportsStepStates;
	private bool _canReadLogs;
	private bool _supportsLogs;
	private IReadOnlyList<string> _earlierExecutionIds = [];

	private string _taskHub = string.Empty;
	private string? _permissionError;
	private string? _loadedInstanceId;

	// The addresses of the screens of the hub this view shows; the scope builds the view anew when the hub changes.
	private WorkflowHubUrls Links => Urls.ForHub(_taskHub);

	// Counts the instances the page has been given, so that what was asked for one is not taken for another.
	private int _instanceVersion;

	// Whether a question is open: a second press can arrive before the page is out of reach behind it.
	private bool _confirming;
	private string _pagePath = string.Empty;
	private RunGraph? _graph;
	private IReadOnlyDictionary<long, RunGraphNodePreview>? _previews;
	private long? _selectedStepId;
	private RunGraphNode? _stepNode;
	private bool _stepLoading;
	private string? _stepError;
	private bool _disposed;
	private WorkflowInstanceResponse? _instance;
	private IReadOnlyList<WorkflowInstanceResponse>? _executions;
	private string? _selectedExecutionId;
	private IReadOnlyList<WorkflowHistoryEventResponse>? _history;
	private string? _historyError;
	private string? _error;
	private string? _refreshError;
	private string? _actionMessage;
	private string? _actionError;
	private bool _actionInFlight;

	// Whether the live service asked for a read while an action ran; it says each change once.
	private bool _refreshSkipped;
	private bool _purged;
	private string? _raiseEventName;
	private string? _raiseEventPayload;
	private bool _canControl;
	private bool _canCreate;
	private bool _canRaiseEvent;
	private bool _canPurge;
	private bool _supportsSuspendResume;
	private bool _supportsRestart;
	private bool _supportsPending;
	private bool _supportsHistoryPages;
	private int _historyRows = HISTORY_ROWS;
	private WorkflowPendingResponse? _pending;
	private string? _pendingError;

	// The execution an accepted rewind or re-run was made for, until another one is current or the wait runs out.
	private string? _awaitedFrom;
	private string? _awaitedMessage;
	private string? _awaitNotice;
	private CancellationTokenSource? _awaitLimit;

	/// <summary>Takes the token of the lifetime once, as the source gives out none after it is disposed.</summary>
	public InstanceDetailView() => _cancellationToken = _cancellationTokenSource.Token;

	/// <summary>Gets or sets the id of the instance.</summary>
	[Parameter]
	[EditorRequired]
	public required string InstanceId { get; set; }

	// What the last crumb calls this page: the name of the workflow once it has been read.
	private string CurrentLabel => string.IsNullOrEmpty(_instance?.Name) ? InstanceId : _instance.Name;

	private string EventNameId => $"{_id}-event-name";

	private string EventPayloadId => $"{_id}-event-payload";

	private string ExecutionSelectId => $"{_id}-execution";

	// The current execution is read as the instance, which is read first and carries the failure.
	private WorkflowInstanceResponse? SelectedExecution
		=> string.Equals(_instance?.ExecutionId, _selectedExecutionId, StringComparison.Ordinal)
			? _instance
			: _executions?.FirstOrDefault(execution => string.Equals(execution.ExecutionId, _selectedExecutionId, StringComparison.Ordinal));

	// Executions are listed newest first, so the one that took over from the selected one stands just before it.
	private WorkflowInstanceResponse? NextExecution
	{
		get
		{
			if (_executions is not { } executions)
			{
				return null;
			}

			for (int index = 1; index < executions.Count; index++)
			{
				if (string.Equals(executions[index].ExecutionId, _selectedExecutionId, StringComparison.Ordinal))
				{
					return executions[index - 1];
				}
			}

			return null;
		}
	}

	// Only a running instance changes by itself, and only its current execution.
	private bool CurrentExecutionRuns
		=> _instance is { Status: "Running", ExecutionId: { } current }
			&& string.Equals(current, _selectedExecutionId, StringComparison.Ordinal);

	// The queue is that of the current execution.
	private bool PollsStepStates => _supportsStepStates && !_stepStatesUnavailable && CurrentExecutionRuns;

	private bool ShowsPending => _supportsPending && _canRead;

	// The record of the current execution is the instance's; an earlier one has its own.
	private WorkflowFailureResponse? RecordedFailure
		=> SelectedExecution is { Status: "Failed", FailureDetails: { } failure } ? failure : null;

	// Logs have a permission of their own; reading the instance does not include it.
	private bool ShowsLogs => _canReadLogs && _supportsLogs;

	// An instance that has not finished can still change, whichever execution is shown; one that has finished does not,
	// unless a rewind or a re-run was accepted and its new execution is awaited.
	private bool Awaiting => _awaitedFrom is not null;

	private bool Follows => !_disposed && !_purged && _instance is { } instance && (!WorkflowStatusText.IsTerminal(instance.Status) || _awaitedFrom is not null);

	/// <inheritdoc/>
	protected override void OnInitialized()
	{
		_taskHub = Hubs.Current;
		Navigation.LocationChanged += OnLocationChanged;
		Trail.Changed += OnTrailChanged;
	}

	/// <inheritdoc/>
	protected override void OnAfterRender(bool firstRender) => SyncFollowing();

	// The service follows the instance while it can change. Nothing is started before the first render of an interactive
	// page: one that is only rendered ahead on the server has no browser to read the choice from and must not open a stream.
	private void SyncFollowing()
	{
		if (_disposed)
		{
			return;
		}

		if (Follows)
		{
			_following ??= LiveService.Subscribe(_taskHub, InstanceId, OnLiveRefreshAsync);
		}
		else
		{
			StopFollowing();
		}
	}

	private void StopFollowing()
	{
		_following?.Dispose();
		_following = null;
	}

	// The service reads from a thread of its own; the page is refreshed in its own context.
	private async Task<WorkflowLiveFollow> OnLiveRefreshAsync(WorkflowLiveRefreshReason reason, CancellationToken cancellationToken)
	{
		WorkflowLiveFollow follow = WorkflowLiveFollow.Finished;

		await InvokeAsync(async () =>
		{
			if (_disposed)
			{
				return;
			}

			await RefreshAsync(reason, cancellationToken).ConfigureAwait(true);

			if (Follows)
			{
				follow = WorkflowLiveFollow.Continue;
			}
			else
			{
				// The service lets go of the subscription itself; the page forgets it so that a restart is followed again.
				_following = null;
			}

			StateHasChanged();
		}).ConfigureAwait(false);

		return follow;
	}

	// The Refresh button: the same read as after a resync, which asks for everything the page may have missed.
	private async Task RefreshNowAsync()
	{
		if (_disposed || _refreshing)
		{
			return;
		}

		CancellationToken cancellationToken = _cancellationToken;
		int version = _instanceVersion;
		_refreshing = true;
		_refreshError = null;

		try
		{
			await RefreshAsync(WorkflowLiveRefreshReason.Resync, cancellationToken).ConfigureAwait(true);
		}
		finally
		{
			if (!IsStale(version))
			{
				_refreshing = false;
			}
		}
	}

	// Whether the page has been left, or moved to another instance, since the version was taken.
	private bool IsStale(int version) => _disposed || version != _instanceVersion;

	/// <inheritdoc/>
	protected override async Task OnParametersSetAsync()
	{
		_pagePath = WorkflowAddress.PathOf(Navigation.Uri);

		// A change of the query alone, such as selecting a step, keeps what is loaded.
		if (string.Equals(_loadedInstanceId, InstanceId, StringComparison.Ordinal))
		{
			return;
		}

		_loadedInstanceId = InstanceId;
		int version = ++_instanceVersion;
		TellTrail();

		// This component stays when the page moves to another instance; what it followed is let go, and the new one is
		// followed once it has been read.
		StopFollowing();
		StopAwaiting();
		_awaitNotice = null;
		_error = null;
		_refreshError = null;
		_actionMessage = null;
		_actionError = null;
		_instance = null;
		_executions = null;
		_selectedExecutionId = null;
		ClearRun();
		_pending = null;
		_pendingError = null;
		_purged = false;
		_raiseEventName = null;
		_raiseEventPayload = null;
		_actionInFlight = false;
		_refreshSkipped = false;
		_refreshing = false;

		// A failure here leaves the actions out; the instance is still read and shown.
		await CheckPermissionsAsync().ConfigureAwait(true);

		// The move that made this one stale reads its own instance.
		if (!IsStale(version))
		{
			await LoadInstanceAsync().ConfigureAwait(true);
		}
	}

	// A failed lookup is not kept, so trying again asks the API again.
	private async Task CheckPermissionsAsync()
	{
		_permissionError = null;
		_canControl = false;
		_canCreate = false;
		_canRaiseEvent = false;
		_canPurge = false;
		_supportsSuspendResume = false;
		_canRead = false;
		_supportsRerun = false;
		_supportsStepStates = false;
		_stepStatesUnavailable = false;
		_canReadLogs = false;
		_supportsLogs = false;
		_supportsRestart = false;
		_supportsPending = false;
		_supportsHistoryPages = false;

		try
		{
			_canControl = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, _cancellationToken).ConfigureAwait(true);
			_canCreate = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CREATE, _cancellationToken).ConfigureAwait(true);
			_canRaiseEvent = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_RAISE_EVENT, _cancellationToken).ConfigureAwait(true);
			_canPurge = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_PURGE, _cancellationToken).ConfigureAwait(true);
			_supportsSuspendResume = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME, _cancellationToken).ConfigureAwait(true);
			_canRead = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_READ, _cancellationToken).ConfigureAwait(true);
			_supportsRerun = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_RERUN, _cancellationToken).ConfigureAwait(true);
			_supportsStepStates = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_STEP_STATES, _cancellationToken).ConfigureAwait(true);
			_canReadLogs = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.LOGS_READ, _cancellationToken).ConfigureAwait(true);
			_supportsLogs = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_LOGS, _cancellationToken).ConfigureAwait(true);
			_supportsRestart = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_RESTART, _cancellationToken).ConfigureAwait(true);
			_supportsPending = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_PENDING, _cancellationToken).ConfigureAwait(true);
			_supportsHistoryPages = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_HISTORY_SUMMARY, _cancellationToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (WorkflowApiCall.IsTransportFailure(exception, _cancellationToken))
		{
			_permissionError = WorkflowApiCall.DescribeError("check your permissions", exception);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		StopFollowing();
		StopAwaiting();
		Navigation.LocationChanged -= OnLocationChanged;
		Trail.Changed -= OnTrailChanged;

		// The trail keeps what a link of this page leads to; another instance page that replaced this one is not touched.
		if (_loadedInstanceId is { } left)
		{
			Trail.Leave(_taskHub, left);
		}

		_cancellationTokenSource.Cancel();
		_cancellationTokenSource.Dispose();
	}
}
