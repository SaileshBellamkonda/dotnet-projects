// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Lists alerts, by default the open and unacknowledged ones, and keeps the list current.</summary>
public sealed partial class AlertListPage
{
	private const int PAGE_SIZE = 50;

	private static readonly TimeSpan _refreshEvery = TimeSpan.FromSeconds(15);

	private static readonly string[] _statuses = ["Open", "Unacknowledged", "Acknowledged", "Resolved"];

	private static readonly string[] _severities = ["Critical", "High", "Medium", "Low"];

	private readonly HashSet<string> _chosenStatuses = new(StringComparer.Ordinal) { "Open", "Unacknowledged" };

	private readonly HashSet<string> _chosenSeverities = new(StringComparer.Ordinal);

	private Dictionary<Guid, AssignmentGroupResponse> _groups = [];

	private IReadOnlyList<AlertResponse>? _alerts;

	private string? _next;

	private Guid? _group;

	private int _pages = 1;

	// Which filters an answer belongs to; an answer for earlier ones is dropped.
	private int _generation;

	private bool _loading;

	private bool _failed;

	private HttpStatusCode? _status;

	private ITimer? _timer;

	[Inject]
	private TimeProvider Clock { get; set; } = default!;

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		await LoadAsync().ConfigureAwait(true);

		(IReadOnlyList<AssignmentGroupResponse>? groups, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		_groups = groups?.ToDictionary(static group => group.Id) ?? [];
	}

	/// <inheritdoc/>
	protected override void OnAfterRender(bool firstRender)
	{
		if (firstRender)
		{
			_timer = Clock.CreateTimer(_ => _ = InvokeAsync(RefreshAsync), state: null, _refreshEvery, _refreshEvery);
		}
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_timer?.Dispose();
		}

		base.Dispose(disposing);
	}

	private async Task RefreshAsync()
	{
		if (_loading || Lifetime.IsCancellationRequested)
		{
			return;
		}

		await LoadAsync().ConfigureAwait(true);
		StateHasChanged();
	}

	private Task ChooseAsync(HashSet<string> chosen, string value, ChangeEventArgs args)
	{
		_ = args.Value is true ? chosen.Add(value) : chosen.Remove(value);
		return ReloadAsync();
	}

	private Task ChooseGroupAsync(ChangeEventArgs args)
	{
		_group = Guid.TryParse(args.Value as string, out Guid group) ? group : null;
		return ReloadAsync();
	}

	private Task ReloadAsync()
	{
		_generation++;
		(_alerts, _next, _pages, _failed) = (null, null, 1, false);
		return LoadAsync();
	}

	// Reads every page that is on the screen again, so that a refresh does not shorten the list.
	private async Task LoadAsync()
	{
		int generation = _generation;
		_loading = true;
		List<AlertResponse> alerts = [];
		string? next = null;

		for (int page = 0; page < _pages && (page == 0 || next is not null); page++)
		{
			ApiResponse<AlertPageResponse>? response = await ReadPageAsync(next).ConfigureAwait(true);

			if (generation != _generation)
			{
				return;
			}

			if (response is not { IsSuccessStatusCode: true, Content: { } content })
			{
				(_failed, _status, _loading) = (true, response?.StatusCode, false);
				return;
			}

			alerts.AddRange(content.Alerts);
			next = content.ContinuationToken;
		}

		(_alerts, _next, _failed, _loading) = (alerts, next, false, false);
	}

	private async Task MoreAsync()
	{
		if (_loading || _next is null || _alerts is null)
		{
			return;
		}

		int generation = _generation;
		_loading = true;
		ApiResponse<AlertPageResponse>? response = await ReadPageAsync(_next).ConfigureAwait(true);

		if (generation != _generation)
		{
			return;
		}

		_loading = false;

		if (response is not { IsSuccessStatusCode: true, Content: { } content })
		{
			(_failed, _status) = (true, response?.StatusCode);
			return;
		}

		_alerts = [.. _alerts, .. content.Alerts];
		_next = content.ContinuationToken;
		_pages++;
		_failed = false;
	}

	private Task<ApiResponse<AlertPageResponse>?> ReadPageAsync(string? continuationToken)
	{
		string[]? statuses = _chosenStatuses.Count == 0 ? null : [.. _statuses.Where(_chosenStatuses.Contains)];
		string[]? severities = _chosenSeverities.Count == 0 ? null : [.. _severities.Where(_chosenSeverities.Contains)];

		return ApiCall.TrySendAsync(
			() => Client.ListAlertsAsync(
				statuses,
				severities,
				_group,
				assigneeUserId: null,
				openedFrom: null,
				openedBefore: null,
				PAGE_SIZE,
				continuationToken,
				Lifetime),
			Lifetime);
	}
}
