// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Components;
using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// The calls of the schedule dialog.
/// </summary>
public sealed partial class ScheduleEditDialog
{
	private const int PREVIEW_COUNT = 5;
	private const string WORKFLOW_KIND = "Workflow";

	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;
	private readonly string _id = $"wf-schedule-edit-{Guid.NewGuid():N}";
	private ScheduleForm _form = new();
	private string _pagePath = string.Empty;
	private IReadOnlyList<DefinitionResponse>? _definitions;
	private IReadOnlyList<DateTime>? _times;
	private string? _error;
	private long _revision;
	private bool _stale;
	private bool _busy;
	private bool _canHide;
	private bool _canSetKey;
	private bool _inputValid = true;
	private bool _showInputErrors;

	// Counts the changes, so that a preview of an earlier entry is dropped.
	private int _edits;

	/// <summary>Takes the token of the lifetime once, as the source gives out none after it is disposed.</summary>
	public ScheduleEditDialog() => _lifetimeToken = _lifetime.Token;

	/// <summary>Gets or sets the task hub of the schedule.</summary>
	[Parameter]
	[EditorRequired]
	public required string TaskHub { get; set; }

	/// <summary>Gets or sets the schedule to change, or <see langword="null"/> to create one.</summary>
	[Parameter]
	public WorkflowScheduleResponse? Schedule { get; set; }

	[CascadingParameter]
	private OverlayReference Overlay { get; set; } = null!;

	[CascadingParameter(Name = BrowserTimeZone.CASCADE_NAME)]
	private TimeZoneInfo? BrowserZone { get; set; }

	private TimeZoneInfo Zone => WorkflowLocalTime.ZoneOf(BrowserZone, Services);

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_pagePath = new Uri(Navigation.Uri).AbsolutePath;
		Navigation.LocationChanged += OnLocationChanged;

		if (Schedule is { } schedule)
		{
			Show(schedule);
		}

		// Without the lists a name is typed and the flag keeps its value; the API still judges what is saved.
		try
		{
			_canHide = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_HIDDEN, _lifetimeToken).ConfigureAwait(true);
			_canSetKey = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_FAIRNESS_KEY, _lifetimeToken).ConfigureAwait(true);

			if (await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.DEFINITION_LIST, _lifetimeToken).ConfigureAwait(true))
			{
				ApiResponse<IReadOnlyList<DefinitionResponse>>? response = await WorkflowApiCall
					.TrySendAsync(() => WorkflowApiClient.ListDefinitionsAsync(TaskHub, _lifetimeToken), _lifetimeToken)
					.ConfigureAwait(true);

				_definitions = response?.Content is { } all
					? [.. all.Where(static definition => string.Equals(definition.Kind, WORKFLOW_KIND, StringComparison.Ordinal))]
					: null;
			}
		}
		catch (Exception exception) when (WorkflowApiCall.IsTransportFailure(exception, _lifetimeToken))
		{
			_error = WorkflowApiCall.DescribeError("check your permissions", exception);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Navigation.LocationChanged -= OnLocationChanged;
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	private void Show(WorkflowScheduleResponse schedule)
	{
		_form = ScheduleForm.From(schedule.Definition, Zone);
		_revision = schedule.Revision;
		_times = null;
		_error = null;
		_stale = false;
		_edits++;
	}

	// Times shown for an earlier entry would mislead.
	private void Change(Action change)
	{
		change();
		_times = null;
		_edits++;
	}

	private string IdOf(string field) => $"{_id}-{field}";

	private void PickDefinition(string? name) => Change(() =>
	{
		_form.Name = name;
		_form.Version = _definitions?.FirstOrDefault(definition => string.Equals(definition.Name, name, StringComparison.Ordinal))?.Version;
	});

	private bool IsUnknownName()
		=> _definitions is not null && !string.IsNullOrEmpty(_form.Name)
			&& !_definitions.Any(definition => string.Equals(definition.Name, _form.Name, StringComparison.Ordinal));

	private string? SelectedSchema()
		=> _definitions?.FirstOrDefault(definition => string.Equals(definition.Name, _form.Name, StringComparison.Ordinal)
			&& string.Equals(definition.Version ?? string.Empty, _form.Version ?? string.Empty, StringComparison.Ordinal))
			?.InputSchema is { ValueKind: JsonValueKind.Object } schema ? schema.GetRawText() : null;

	private WorkflowScheduleDefinitionModel? Build()
	{
		_stale = false;
		_showInputErrors = !_inputValid;
		_error = _form.TryBuild(Zone, out WorkflowScheduleDefinitionModel? definition);

		if (_error is null && !_inputValid)
		{
			_error = "The input does not fit the definition. Correct the marked fields.";
			return null;
		}

		return definition;
	}

	private async Task PreviewAsync()
	{
		if (_busy || Build() is not { } definition)
		{
			return;
		}

		int edits = _edits;
		_busy = true;
		_times = null;

		ApiResponse<WorkflowSchedulePreviewResponse>? response = await WorkflowApiCall
			.TrySendAsync(
				() => ScheduleApiClient.PreviewScheduleDefinitionAsync(TaskHub, new PreviewWorkflowScheduleRequest { Definition = definition, Count = PREVIEW_COUNT }, _lifetimeToken),
				_lifetimeToken)
			.ConfigureAwait(true);

		_busy = false;

		if (edits != _edits)
		{
			return;
		}

		if (response is { IsSuccessStatusCode: true, Content: { } preview })
		{
			_times = preview.DueTimes;
		}
		else
		{
			_error = WorkflowApiCall.DescribeRefusal("preview the schedule", response);
		}
	}

	private async Task SaveAsync()
	{
		if (_busy || Build() is not { } definition)
		{
			return;
		}

		_busy = true;

		ApiResponse<WorkflowScheduleResponse>? response = await WorkflowApiCall
			.TrySendAsync(
				() => Schedule is { } stored
					? ScheduleApiClient.UpdateScheduleAsync(TaskHub, stored.Definition.Id, new UpdateWorkflowScheduleRequest { Revision = _revision, Definition = definition }, _lifetimeToken)
					: ScheduleApiClient.CreateScheduleAsync(TaskHub, definition, _lifetimeToken),
				_lifetimeToken)
			.ConfigureAwait(true);

		// The dialog was left while the call ran.
		if (_lifetimeToken.IsCancellationRequested)
		{
			return;
		}

		_busy = false;

		if (response is { IsSuccessStatusCode: true, Content: { } saved })
		{
			Overlay.Close(saved);
			return;
		}

		_error = WorkflowApiCall.DescribeRefusal("save the schedule", response);
		_stale = Schedule is not null && response?.StatusCode == HttpStatusCode.Conflict;
	}

	private async Task ReloadAsync()
	{
		if (_busy || Schedule is not { } stored)
		{
			return;
		}

		_busy = true;

		ApiResponse<WorkflowScheduleResponse>? response = await WorkflowApiCall
			.TrySendAsync(() => ScheduleApiClient.GetScheduleAsync(TaskHub, stored.Definition.Id, _lifetimeToken), _lifetimeToken)
			.ConfigureAwait(true);

		if (_lifetimeToken.IsCancellationRequested)
		{
			return;
		}

		_busy = false;

		if (response is { IsSuccessStatusCode: true, Content: { } current })
		{
			Show(current);
		}
		else
		{
			_error = WorkflowApiCall.DescribeRefusal("read the schedule", response);
		}
	}

	private RenderFragment Field(string field, string label, string? value, Action<string?> change, string? hint = null, bool readOnly = false, string? type = null) => builder =>
	{
		builder.OpenElement(0, "div");
		builder.AddAttribute(1, "class", "wf-field");
		builder.OpenComponent<Label>(2);
		builder.AddComponentParameter(3, nameof(Label.For), IdOf(field));
		builder.AddComponentParameter(4, nameof(Label.ChildContent), (RenderFragment)(content => content.AddContent(0, label)));
		builder.CloseComponent();
		RenderInput(builder, field, value, change, readOnly, type);

		if (hint is not null)
		{
			builder.OpenElement(20, "p");
			builder.AddAttribute(21, "class", "ui-text-muted wf-field-hint");
			builder.AddContent(22, hint);
			builder.CloseElement();
		}

		builder.CloseElement();
	};

	private void RenderInput(RenderTreeBuilder builder, string field, string? value, Action<string?> change, bool readOnly, string? type)
	{
		builder.OpenComponent<Input>(5);
		builder.AddComponentParameter(6, nameof(Input.Value), value);
		builder.AddComponentParameter(7, nameof(Input.ValueChanged), EventCallback.Factory.Create<string?>(this, entered => Change(() => change(entered))));
		builder.AddMultipleAttributes(8, new Dictionary<string, object>(StringComparer.Ordinal)
		{
			["id"] = IdOf(field),
			["type"] = type ?? "text",
			["readonly"] = readOnly,
			["data-testid"] = $"wf-schedule-edit-{field}",
		});
		builder.CloseComponent();
	}

	// A page keeps its view in the query and may replace it while the dialog is open, which stays on the page.
	private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
	{
		if (!string.Equals(new Uri(e.Location).AbsolutePath, _pagePath, StringComparison.Ordinal))
		{
			_ = InvokeAsync(Cancel);
		}
	}

	private void Cancel() => Overlay.Cancel();
}
