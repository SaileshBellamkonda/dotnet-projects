// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Shows the schedule of a group and hands shifts over and takes them back.</summary>
public sealed partial class SchedulePage
{
	private const string OFFSET_FORMAT = "yyyy-MM-dd HH:mm zzz";

	private const int DAYS = 14;

	private IReadOnlyList<AssignmentGroupResponse>? _groups;

	private IReadOnlyList<ScheduleSegmentResponse>? _segments;

	private IReadOnlyList<OverrideResponse> _overrides = [];

	private IReadOnlyList<UserResponse> _accounts = [];

	private Dictionary<Guid, string> _users = [];

	private IReadOnlyList<(Guid Id, string Name)> _people = [];

	private Guid _group;

	private DateTimeOffset _from;

	private Guid? _me;

	private bool _canRespond;

	private bool _canManage;

	private bool _failed;

	private HttpStatusCode? _status;

	private string? _replaced;

	private string? _user;

	private string? _start;

	private string? _end;

	private string? _reason;

	[Inject]
	private TimeProvider Clock { get; set; } = default!;

	[CascadingParameter(Name = BrowserTimeZone.CASCADE_NAME)]
	private TimeZoneInfo? BrowserZone { get; set; }

	private TimeZoneInfo Zone => BrowserZone ?? Clock.LocalTimeZone;

	private DateTimeOffset Until => _from.AddDays(DAYS);

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_from = Clock.GetUtcNow();
		_canRespond = await MayAsync(OpsRotaPlusApiPolicyNames.RESPOND).ConfigureAwait(true);
		_canManage = await MayAsync(OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(true);

		ApiResponse<MeResponse>? me = await ApiCall.TrySendAsync(() => Client.GetMeAsync(Lifetime), Lifetime).ConfigureAwait(true);
		_me = me?.Content?.UserId;
		_replaced = _canManage ? string.Empty : _me?.ToString();

		(IReadOnlyList<UserResponse>? users, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListUsersAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		_accounts = users ?? [];
		_users = _accounts.ToDictionary(static user => user.Id, static user => user.FullName ?? user.UserId);
		_people = [.. _accounts.Where(static user => user.IsActive)
			.Select(static user => (user.Id, Name: user.FullName ?? user.UserId))
			.OrderBy(static person => person.Name, StringComparer.OrdinalIgnoreCase)];

		await ReloadAsync().ConfigureAwait(true);
	}

	private async Task ReloadAsync()
	{
		_failed = false;

		if (_groups is null)
		{
			(IReadOnlyList<AssignmentGroupResponse>? groups, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
				(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

			if (groups is null)
			{
				(_failed, _status) = (true, status);
				return;
			}

			_groups = [.. groups.Where(static group => group.IsActive).OrderBy(static group => group.GroupName, StringComparer.OrdinalIgnoreCase)];
			_group = _groups.Count > 0 ? _groups[0].Id : Guid.Empty;
		}

		if (_groups.Count == 0)
		{
			return;
		}

		(IReadOnlyList<ScheduleSegmentResponse>? segments, HttpStatusCode? scheduleStatus) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.GetScheduleAsync(_group, _from, Until, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		IReadOnlyList<OverrideResponse>? overrides = null;

		if (segments is not null)
		{
			(overrides, scheduleStatus) = await ApiCall.ReadAllAsync(
				(skip, take) => Client.ListOverridesAsync(_group, _from, Until, includeCancelled: false, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		}

		if (segments is null || overrides is null)
		{
			(_failed, _status) = (true, scheduleStatus);
			return;
		}

		_segments = [.. segments.OrderBy(static segment => segment.StartTime)];
		_overrides = [.. overrides.OrderBy(static item => item.StartTime)];
	}

	private Task ChooseGroupAsync(ChangeEventArgs args)
	{
		if (Guid.TryParse(args.Value as string, out Guid group))
		{
			(_group, _segments, Notice) = (group, null, null);
		}

		return ReloadAsync();
	}

	private Task MoveAsync(int periods)
	{
		(_from, _segments) = (_from.AddDays(periods * DAYS), null);
		return ReloadAsync();
	}

	// The API keeps the account that made a change, which is the user id of a user of the rota or something else.
	private string Author(OverrideResponse item)
		=> _accounts.FirstOrDefault(user => string.Equals(user.UserId, item.CreatedBy, StringComparison.Ordinal))?.FullName ?? item.CreatedBy;

	private static string NoticeState(OverrideResponse item)
		=> item.NotifiedAt is null ? "Not notified yet." : "Notified.";

	private bool MayCancel(OverrideResponse item)
		=> _canRespond
			&& (_canManage || (item.ReplacedUserId is { } replaced && replaced == _me))
			&& item.EndTime > Clock.GetUtcNow().UtcDateTime;

	private string? Hint(string? text, bool later)
	{
		if (TypedTime.TryRead(text, Zone, later, out TypedTime? time, out bool skipped))
		{
			return time.Ambiguous
				? $"The clock shows this time twice; the {(later ? "later" : "earlier")} one is taken, offset {time.Offset}."
				: $"Offset {time.Offset}";
		}

		return skipped ? "The clock skips this time." : null;
	}

	private async Task SaveAsync()
	{
		if (!Guid.TryParse(_user, out Guid user))
		{
			Notice = "Choose the new person.";
			return;
		}

		bool hasStart = TypedTime.TryRead(_start, Zone, later: false, out TypedTime? start, out bool startSkipped);
		bool hasEnd = TypedTime.TryRead(_end, Zone, later: true, out TypedTime? end, out bool endSkipped);

		if (startSkipped || endSkipped)
		{
			Notice = "That time does not exist: the clocks are put forward over it.";
			return;
		}

		if (!hasStart || !hasEnd)
		{
			Notice = "Give a start and an end.";
			return;
		}

		if (end!.Instant <= start!.Instant)
		{
			Notice = "The end must be after the start.";
			return;
		}

		CreateOverrideRequest request = new()
		{
			AssignmentGroupId = _group,
			ReplacedUserId = Guid.TryParse(_replaced, out Guid replaced) ? replaced : null,
			UserId = user,
			StartTime = start.Instant.ToUniversalTime(),
			EndTime = end.Instant.ToUniversalTime(),
			Reason = string.IsNullOrWhiteSpace(_reason) ? null : _reason.Trim()
		};

		if (await ChangeAsync(async () => await Client.CreateOverrideAsync(request, Lifetime).ConfigureAwait(false), "The shift is handed over.").ConfigureAwait(true))
		{
			(_user, _start, _end, _reason) = (null, null, null, null);
			await ReloadAsync().ConfigureAwait(true);
		}
	}

	private async Task CancelAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.CancelOverrideAsync(id, Lifetime), "The override is cancelled.").ConfigureAwait(true))
		{
			await ReloadAsync().ConfigureAwait(true);
		}
	}
}
