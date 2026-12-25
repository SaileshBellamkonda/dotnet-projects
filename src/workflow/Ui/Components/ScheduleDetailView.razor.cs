// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Components;
using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// The reads and actions of the page of one schedule.
/// </summary>
public sealed partial class ScheduleDetailView
{
	private const int NEXT_COUNT = 5;

	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;
	private string _taskHub = string.Empty;
	private string? _loadedId;
	private WorkflowScheduleResponse? _schedule;
	private IReadOnlyList<DateTime> _next = [];
	private ViewStateKind? _state;
	private string? _stateMessage;
	private string? _previewError;
	private string? _actionMessage;
	private string? _actionError;
	private bool _canManage;
	private bool _busy;

	// Names one wish to trigger. It is kept while the outcome is unknown, so that pressing again cannot start a second run.
	private string? _triggerId;

	// Counts the schedules the page was given, so that an answer about an earlier one is dropped.
	private int _version;

	/// <summary>Takes the token of the lifetime once, as the source gives out none after it is disposed.</summary>
	public ScheduleDetailView() => _lifetimeToken = _lifetime.Token;

	/// <summary>Gets or sets the id of the schedule.</summary>
	[Parameter]
	[EditorRequired]
	public required string ScheduleId { get; set; }

	// The addresses of the screens of the hub this view shows; the scope builds the view anew when the hub changes.
	private WorkflowHubUrls Links => Urls.ForHub(_taskHub);

	/// <inheritdoc/>
	protected override void OnInitialized() => _taskHub = Hubs.Current;

	/// <inheritdoc/>
	protected override Task OnParametersSetAsync()
	{
		if (string.Equals(_loadedId, ScheduleId, StringComparison.Ordinal))
		{
			return Task.CompletedTask;
		}

		_loadedId = ScheduleId;
		_version++;
		_schedule = null;
		_next = [];
		_busy = false;
		_triggerId = null;
		_actionMessage = null;
		_actionError = null;

		return LoadAsync();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	private async Task LoadAsync()
	{
		int version = _version;
		_state = null;
		_stateMessage = null;

		try
		{
			if (!await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.SCHEDULES, _lifetimeToken).ConfigureAwait(true))
			{
				_state = ViewStateKind.FeatureOff;
				_stateMessage = ScheduleText.FEATURE_OFF;
				return;
			}

			_canManage = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.SCHEDULES_MANAGE, _lifetimeToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (WorkflowApiCall.IsTransportFailure(exception, _lifetimeToken))
		{
			_state = ViewStateKind.Error;
			_stateMessage = WorkflowApiCall.DescribeError("check your permissions", exception);
			return;
		}

		ApiResponse<WorkflowScheduleResponse>? response = await WorkflowApiCall
			.TrySendAsync(() => ScheduleApiClient.GetScheduleAsync(_taskHub, ScheduleId, _lifetimeToken), _lifetimeToken)
			.ConfigureAwait(true);

		if (version != _version)
		{
			return;
		}

		if (response is not { IsSuccessStatusCode: true, Content: { } schedule })
		{
			_schedule = null;
			_state = WorkflowApiCall.StateOf(response?.StatusCode);
			_stateMessage = _state == ViewStateKind.Error ? WorkflowApiCall.DescribeRefusal("load schedule", response) : null;
			return;
		}

		_schedule = schedule;
		await LoadNextAsync(version).ConfigureAwait(true);
	}

	private async Task LoadNextAsync(int version)
	{
		ApiResponse<WorkflowSchedulePreviewResponse>? response = await WorkflowApiCall
			.TrySendAsync(() => ScheduleApiClient.PreviewScheduleAsync(_taskHub, ScheduleId, NEXT_COUNT, _lifetimeToken), _lifetimeToken)
			.ConfigureAwait(true);

		if (version != _version)
		{
			return;
		}

		_previewError = response is { IsSuccessStatusCode: true } ? null : WorkflowApiCall.DescribeRefusal("load the next runs", response);
		_next = response?.Content?.DueTimes ?? [];
	}

	private Task PauseAsync() => ActAsync(
		"pause the schedule",
		() => ScheduleApiClient.PauseScheduleAsync(_taskHub, ScheduleId, _lifetimeToken),
		static _ => "Paused.");

	private Task ResumeAsync() => ActAsync(
		"resume the schedule",
		() => ScheduleApiClient.ResumeScheduleAsync(_taskHub, ScheduleId, _lifetimeToken),
		static _ => "Resumed.");

	private Task TriggerAsync() => ActAsync(
		"trigger the schedule",
		SendTriggerAsync,
		static start => start is null ? "Triggered." : start.Status == "AlreadyStarted" ? $"{start.InstanceId} was started before." : $"Started {start.InstanceId}.");

	private async Task<ApiResponse<WorkflowScheduleStartResponse>> SendTriggerAsync()
	{
		_triggerId ??= Guid.NewGuid().ToString("N");
		ApiResponse<WorkflowScheduleStartResponse> response = await ScheduleApiClient
			.TriggerScheduleAsync(_taskHub, ScheduleId, new TriggerWorkflowScheduleRequest { RequestId = _triggerId }, _lifetimeToken)
			.ConfigureAwait(true);

		// A server failure or a timeout does not say whether the run was started.
		if (response.StatusCode is { } status && status < HttpStatusCode.InternalServerError && status != HttpStatusCode.RequestTimeout)
		{
			_triggerId = null;
		}

		return response;
	}

	private Task BackfillAsync(BackfillWorkflowScheduleRequest request) => ActAsync(
		"backfill the schedule",
		() => ScheduleApiClient.BackfillScheduleAsync(_taskHub, ScheduleId, request, _lifetimeToken),
		static result => result?.Starts.Count is { } count and > 0
			? string.Create(CultureInfo.InvariantCulture, $"Backfilled {count} due times.")
			: "The range has no due time.");

	private async Task EditAsync()
	{
		if (_busy || _schedule is not { } schedule)
		{
			return;
		}

		int version = _version;
		_busy = true;
		OverlayResult result = await Overlays.ShowDialogAsync<ScheduleEditDialog>(
			"Edit schedule",
			new OverlayParameters()
				.Add(nameof(ScheduleEditDialog.TaskHub), _taskHub)
				.Add(nameof(ScheduleEditDialog.Schedule), schedule),
			new OverlayOptions { ShowCloseButton = false, ScrollableBody = true }).ConfigureAwait(true);

		if (version != _version)
		{
			return;
		}

		if (result.Data is WorkflowScheduleResponse)
		{
			_actionError = null;
			_actionMessage = "Saved.";
		}

		// Read also after a cancel: the dialog may have found that the schedule moved on.
		await LoadAsync().ConfigureAwait(true);

		if (version == _version)
		{
			_busy = false;
		}
	}

	private async Task DeleteAsync()
	{
		if (_busy)
		{
			return;
		}

		int version = _version;
		_busy = true;
		(bool confirmed, _) = await ConfirmDialog.AskAsync(
			Overlays,
			"Delete schedule",
			$"Delete the schedule '{ScheduleId}'? Instances it has started keep running.",
			"Delete",
			UiTone.Error).ConfigureAwait(true);

		if (version != _version)
		{
			return;
		}

		if (!confirmed)
		{
			_busy = false;
			return;
		}

		ApiResponse<string>? response = await WorkflowApiCall
			.TrySendAsync(() => ScheduleApiClient.DeleteScheduleAsync(_taskHub, ScheduleId, _lifetimeToken), _lifetimeToken)
			.ConfigureAwait(true);

		if (version != _version)
		{
			return;
		}

		_busy = false;

		if (response is { IsSuccessStatusCode: true })
		{
			Navigation.NavigateTo(Links.Schedules);
			return;
		}

		_actionMessage = null;
		_actionError = WorkflowApiCall.DescribeRefusal("delete the schedule", response);
	}

	// Every action ends with a read, also a refused one: a conflict means the schedule or its runs moved on.
	private async Task ActAsync<T>(string action, Func<Task<ApiResponse<T>>> call, Func<T?, string> done)
	{
		// A second press can arrive before the button is drawn disabled.
		if (_busy)
		{
			return;
		}

		int version = _version;
		_busy = true;
		_actionError = null;
		_actionMessage = null;

		ApiResponse<T>? response = await WorkflowApiCall.TrySendAsync(call, _lifetimeToken).ConfigureAwait(true);

		if (version != _version)
		{
			return;
		}

		if (response is { IsSuccessStatusCode: true })
		{
			_actionMessage = done(response.Content);
		}
		else
		{
			_actionError = WorkflowApiCall.DescribeRefusal(action, response);
		}

		await LoadAsync().ConfigureAwait(true);

		if (version == _version)
		{
			_busy = false;
		}
	}

	private static List<KeyValueItem> Details(WorkflowScheduleResponse schedule)
	{
		WorkflowScheduleDefinitionModel definition = schedule.Definition;

		return
		[
			new("Workflow", definition.WorkflowName),
			new("Version", definition.WorkflowVersion ?? "Latest"),
			new("Timing", ScheduleText.Timing(definition)),
			new("Overlap", definition.Overlap),
			new("Catch-up window", definition.CatchUpWindow?.ToString() ?? "Default"),
			new("Starts at") { Content = RenderInstant(definition.StartAt) },
			new("Ends at") { Content = RenderInstant(definition.EndAt) },
			new("Next due") { Content = RenderInstant(schedule.NextDueAt) },
			new("Last due") { Content = RenderInstant(schedule.LastDueAt) },
			new("Waiting for the run to end") { Content = RenderInstant(schedule.BufferedDueAt) },
			new("Missed", schedule.MissedCount.ToString(CultureInfo.InvariantCulture)),
			new("Skipped", schedule.SkippedCount.ToString(CultureInfo.InvariantCulture)),
			new("Hidden instances", definition.IsHidden ? "Yes" : "No"),
			new("Tags", definition.Tags is { Count: > 0 } tags ? string.Join(", ", tags.Select(static tag => $"{tag.Key}: {tag.Value}")) : null),
			new("Note", definition.Note),
			new("Created by", schedule.CreatedBy),
			new("Created") { Content = RenderInstant(schedule.CreatedAt) },
			new("Updated by", schedule.UpdatedBy),
			new("Updated") { Content = RenderInstant(schedule.UpdatedAt) },
		];
	}

	private static RenderFragment RenderInstant(DateTime? instant) => builder =>
	{
		builder.OpenComponent<LocalTime>(0);
		builder.AddComponentParameter(1, nameof(LocalTime.Value), (DateTimeOffset?)instant);
		builder.CloseComponent();
	};
}
