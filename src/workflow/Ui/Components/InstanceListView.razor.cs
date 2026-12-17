// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>The instances of a task hub: filtered, paged and controlled, one or several at a time.</summary>
[SuppressMessage("Design", "CA1063:Implement IDisposable Correctly", Justification = "A component holds managed resources only and has no finalizer; the renderer disposes it.")]
[SuppressMessage("Usage", "CA1816:Dispose methods should call SuppressFinalize", Justification = "A component holds managed resources only and has no finalizer; the renderer disposes it.")]
public partial class InstanceListView
{
	private const int PAGE_SIZE = 50;
	private const string TOTAL_HEADER = "X-Total-Count";
	private const string CREATED_SORT_KEY = "created";
	private const string ACCEPTED = "Accepted";
	private const string DATE_TIME_INPUT = "datetime-local";

	// Stands for "All" in the status field, whose items cannot hold an empty value.
	private const string ANY_STATUS = "any";

	// The most instances the API controls in one request, and the most it is worth naming when it refused some.
	private const int MAXIMUM_BULK = 100;
	private const int REFUSED_LISTED = 5;

	/// <summary>One control action on several instances: what it is called and which instances it applies to.</summary>
	private sealed record BulkOperation(
		string Verb,
		string Past,
		string Action,
		string Effect,
		UiTone Tone,
		string Applicable,
		Func<string, bool> AppliesTo,
		Func<IWorkflowApiClient, string, BulkControlRequest, CancellationToken, Task<ApiResponse<BulkControlResponse>>> SendAsync);

	private static readonly BulkOperation _terminate = new(
		"Terminate",
		"Termination",
		"terminate the workflows",
		"This terminates the instances immediately. They cannot be resumed.",
		UiTone.Error,
		"running, pending or suspended",
		static status => status is WorkflowStatusText.RUNNING or WorkflowStatusText.PENDING or WorkflowStatusText.SUSPENDED,
		static (client, taskHub, request, cancellationToken) => client.TerminateWorkflowsAsync(taskHub, request, cancellationToken));

	private static readonly BulkOperation _suspend = new(
		"Suspend",
		"Suspension",
		"suspend the workflows",
		"This suspends the instances. They are not dispatched until resumed.",
		UiTone.Warning,
		"running",
		static status => status is WorkflowStatusText.RUNNING,
		static (client, taskHub, request, cancellationToken) => client.SuspendWorkflowsAsync(taskHub, request, cancellationToken));

	private static readonly BulkOperation _resume = new(
		"Resume",
		"Resume",
		"resume the workflows",
		"This resumes the dispatch of the instances.",
		UiTone.Primary,
		"suspended",
		static status => status is WorkflowStatusText.SUSPENDED,
		static (client, taskHub, request, cancellationToken) => client.ResumeWorkflowsAsync(taskHub, request, cancellationToken));

	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;
	private readonly string _id = $"wf-instances-{Guid.NewGuid():N}";
	private string _taskHub = string.Empty;
	private string _pagePath = string.Empty;
	private InstanceFilters _filters = InstanceFilters.None;
	private string? _namePrefix;
	private string? _status;
	private string? _tag;
	private string? _idPrefix;
	private string? _createdFrom;
	private string? _createdTo;
	private string? _completedFrom;
	private string? _completedTo;
	// The order picked in the field and not applied yet.
	private string? _sort;
	private string? _rememberedOrder;
	private bool _orderRead;
	private TimeZoneInfo? _shownZone;
	private List<WorkflowInstanceResponse>? _instances;
	private string? _continuationToken;
	private long? _total;
	private ViewStateKind? _state;
	private string? _stateMessage;
	private string? _moreError;
	private string? _filterError;
	private string? _permissionError;
	private string? _actionMessage;
	private string? _actionError;
	private string? _actionWarning;
	private bool _canPurge;
	private bool _canQuery;
	private bool _canControl;
	private bool _canSuspend;
	private bool _canShowHidden;
	// What the box shows, applied or not, as the other filter fields do.
	private bool _showHidden;
	private bool _loading;
	private bool _loadingMore;
	private bool _sending;

	// Whether a question is open: a second press can arrive before the page is out of reach behind it.
	private bool _confirming;
	private bool _disposed;

	// Counts the reads, so that the answer to an older one is dropped.
	private int _version;

	[CascadingParameter(Name = BrowserTimeZone.CASCADE_NAME)]
	private TimeZoneInfo? BrowserZone { get; set; }

	private TimeZoneInfo Zone => WorkflowLocalTime.ZoneOf(BrowserZone, Services);

	// The order of the address, or else the one the user chose last, newest first until one was chosen. An API that
	// cannot order is left to its own order.
	private string ShownOrder
		=> _filters.Sort ?? (_canQuery ? _rememberedOrder ?? InstanceFilters.NEWEST_FIRST : InstanceFilters.OLDEST_FIRST);

	private bool NewestFirst => ShownOrder == InstanceFilters.NEWEST_FIRST;

	// The addresses of the screens of the hub this view shows; the scope builds the view anew when the hub changes.
	private WorkflowHubUrls Links => Urls.ForHub(_taskHub);

	/// <summary>Takes the token of the lifetime once, as the source gives out none after it is disposed.</summary>
	public InstanceListView() => _lifetimeToken = _lifetime.Token;

	/// <inheritdoc/>
	protected override void OnInitialized()
	{
		_taskHub = Hubs.Current;
		_pagePath = WorkflowAddress.PathOf(Navigation.Uri);
		ShowFilters(InstanceFilters.From(Navigation.Uri));
		Navigation.LocationChanged += OnLocationChanged;
	}

	/// <inheritdoc/>
	protected override void OnParametersSet()
	{
		// The browser tells its time zone only after the first render, and the time inputs are in it. Blazor also calls this
		// when the first read ends on a screen that was left meanwhile, whose services may be gone.
		if (!_disposed && _shownZone is not null && !_shownZone.Equals(Zone))
		{
			ShowTimes();
		}
	}

	/// <inheritdoc/>
	protected override Task OnInitializedAsync() => ReloadAsync();

	/// <summary>Stops watching the address and ends any read.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		Navigation.LocationChanged -= OnLocationChanged;
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	// Without the answer the list is read and shown all the same, with nothing that would change an instance, and the message says why.
	// A failed lookup is not kept, so the next load asks the API again.
	private async Task CheckPermissionsAsync()
	{
		_permissionError = null;

		try
		{
			_canPurge = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_PURGE, _lifetimeToken).ConfigureAwait(true)
				&& await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_PURGE, _lifetimeToken).ConfigureAwait(true);
			_canQuery = await Permissions.IsGrantedAsync(WorkflowUiPermissions.INSTANCES, _lifetimeToken).ConfigureAwait(true);
			_canControl = await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, _lifetimeToken).ConfigureAwait(true)
				&& await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL, _lifetimeToken).ConfigureAwait(true);
			_canSuspend = _canControl
				&& await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME, _lifetimeToken).ConfigureAwait(true);
			_canShowHidden = await Permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_HIDDEN, _lifetimeToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (WorkflowApiCall.IsTransportFailure(exception, _lifetimeToken))
		{
			_canPurge = false;
			_canQuery = false;
			_canControl = false;
			_canSuspend = false;
			_canShowHidden = false;
			_permissionError = WorkflowApiCall.DescribeError("check your permissions", exception);
		}
	}

	private void ShowFilters(InstanceFilters filters)
	{
		_filters = filters;
		ListReturn.Remember(Hubs.Current, filters);
		_namePrefix = filters.NamePrefix;
		_idPrefix = filters.InstanceIdPrefix;
		_status = filters.Status ?? string.Empty;
		_tag = filters.Tag;
		_showHidden = filters.ShowHidden;
		_sort = null;
		ShowTimes();
	}

	private void ShowTimes()
	{
		_shownZone = Zone;
		_createdFrom = WorkflowLocalTime.ToInput(_filters.CreatedFrom, _shownZone);
		_createdTo = WorkflowLocalTime.ToInput(_filters.CreatedTo, _shownZone);
		_completedFrom = WorkflowLocalTime.ToInput(_filters.CompletedFrom, _shownZone);
		_completedTo = WorkflowLocalTime.ToInput(_filters.CompletedTo, _shownZone);
	}

	private async Task ReloadAsync()
	{
		if (_disposed)
		{
			return;
		}

		int version = ++_version;
		_loading = true;
		_loadingMore = false;
		_instances = null;
		_continuationToken = null;
		_total = null;
		_state = null;
		_stateMessage = null;
		_moreError = null;

		// The permissions are read with every load, so that Refresh and Try again read them again after a failure.
		await CheckPermissionsAsync().ConfigureAwait(true);

		if (_disposed || version != _version)
		{
			return;
		}

		if (_canQuery && !_orderRead)
		{
			await ReadOrderAsync().ConfigureAwait(true);

			if (_disposed || version != _version)
			{
				return;
			}
		}

		ApiResponse<WorkflowPageResponse>? response = await ListAsync(continuationToken: null).ConfigureAwait(true);

		if (_disposed || version != _version)
		{
			return;
		}

		_loading = false;

		if (response is { IsSuccessStatusCode: true, Content: { } page })
		{
			_instances = [.. page.Instances];
			_continuationToken = page.ContinuationToken;
			_total = TotalOf(response);
		}
		else
		{
			_state = WorkflowApiCall.StateOf(response?.StatusCode);
			_stateMessage = _state == ViewStateKind.Error ? WorkflowApiCall.DescribeRefusal("load workflows", response) : null;
		}
	}

	private async Task LoadMoreAsync()
	{
		if (_continuationToken is not { } token || _instances is null)
		{
			return;
		}

		int version = _version;
		_loadingMore = true;
		_moreError = null;
		ApiResponse<WorkflowPageResponse>? response = await ListAsync(token).ConfigureAwait(true);

		if (_disposed || version != _version)
		{
			return;
		}

		_loadingMore = false;

		if (response is { IsSuccessStatusCode: true, Content: { } page })
		{
			_instances = [.. _instances, .. page.Instances];
			_continuationToken = page.ContinuationToken;
		}
		else
		{
			_moreError = WorkflowApiCall.DescribeRefusal("load more workflows", response);
		}
	}

	// The total costs the API a second query, so it is asked for with the first page only.
	private Task<ApiResponse<WorkflowPageResponse>?> ListAsync(string? continuationToken)
		=> WorkflowApiCall.TrySendAsync(
			() => WorkflowApiClient.ListWorkflowsAsync(
				_taskHub,
				namePrefix: _filters.NamePrefix,
				instanceIdPrefix: _filters.InstanceIdPrefix,
				runtimeStatus: _filters.Status is { } status ? [status] : null,
				tag: _filters.Tag is { } tag ? [tag] : null,
				createdTimeFrom: _filters.CreatedFrom,
				createdTimeTo: _filters.CreatedTo,
				pageSize: PAGE_SIZE,
				continuationToken: continuationToken,
				includeTotal: continuationToken is null ? true : null,
				completedTimeFrom: _filters.CompletedFrom,
				completedTimeTo: _filters.CompletedTo,
				sort: NewestFirst ? InstanceFilters.NEWEST_FIRST : null,
				// An API that does not know the flag would ignore it, so it is not sent there, whatever the address says.
				includeHidden: _canShowHidden && _filters.ShowHidden ? true : null,
				cancellationToken: _lifetimeToken),
			_lifetimeToken);

	private static long? TotalOf(ApiResponse<WorkflowPageResponse> response)
		=> response.Headers?.TryGetValues(TOTAL_HEADER, out IEnumerable<string>? values) == true
			&& long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out long total)
				? total
				: null;

	// Showing hidden instances leaves nothing out, so it is no reason for an empty list.
	private string EmptyText()
	{
		string text = (_filters with { ShowHidden = false }).IsDefault ? "No workflow instances found." : "No workflow instances match these filters.";
		return _canShowHidden && !_filters.ShowHidden ? $"{text} Hidden instances, including most sub-workflows, are not listed." : text;
	}

	private static string TotalText(long total)
		=> string.Create(CultureInfo.InvariantCulture, $"{total} {(total == 1 ? "instance" : "instances")}");

	private string IdOf(string field) => $"{_id}-{field}";

	private List<RecordColumn<WorkflowInstanceResponse>> Columns() =>
	[
		new("Instance") { Template = RenderInstance },
		new("Name") { Text = static instance => instance.Name },
		new("Status") { Template = RenderStatus },
		new("Created") { Template = RenderCreated, SortKey = _canQuery ? CREATED_SORT_KEY : null },
		new("Completed") { Template = RenderCompleted },
		new("Scheduled start") { Template = RenderScheduledStart },
	];
}
