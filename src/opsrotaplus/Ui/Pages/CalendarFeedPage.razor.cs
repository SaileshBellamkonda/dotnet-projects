// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Creates calendar feeds, shows the address of a new one once, and revokes feeds.</summary>
public sealed partial class CalendarFeedPage
{
	private const string USER = "user";

	private IReadOnlyList<CalendarFeedResponse>? _feeds;

	private IReadOnlyList<AssignmentGroupResponse> _groups = [];

	private Dictionary<Guid, string> _users = [];

	private IReadOnlyList<(Guid Id, string Name)> _people = [];

	private Guid? _me;

	private bool _canManage;

	private bool _failed;

	private HttpStatusCode? _status;

	private string _kind = USER;

	private string? _subject;

	/// <summary>Gets the address of the feed just created. It is a secret: it lives only while this screen shows it.</summary>
	internal string? Address { get; private set; }

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_canManage = await MayAsync(OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(true);

		ApiResponse<MeResponse>? me = await ApiCall.TrySendAsync(() => Client.GetMeAsync(Lifetime), Lifetime).ConfigureAwait(true);
		_me = me?.Content?.UserId;
		_subject = _me?.ToString();
		_users = await ReadUserNamesAsync().ConfigureAwait(true);
		_people = [.. _users.Select(static user => (user.Key, user.Value)).OrderBy(static person => person.Value, StringComparer.OrdinalIgnoreCase)];

		(IReadOnlyList<AssignmentGroupResponse>? groups, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		_groups = groups ?? [];

		await LoadAsync().ConfigureAwait(true);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		Address = null;
		base.Dispose(disposing);
	}

	private async Task LoadAsync()
	{
		_failed = false;
		(IReadOnlyList<CalendarFeedResponse>? feeds, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListCalendarFeedsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (feeds is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_feeds = feeds;
	}

	private void ChooseKind(ChangeEventArgs args)
	{
		_kind = args.Value as string ?? USER;
		_subject = _kind == USER ? _me?.ToString() : _groups.FirstOrDefault(static group => group.IsActive)?.Id.ToString();
	}

	private string Subject(CalendarFeedResponse feed)
		=> feed.SubjectKind == USER
			? $"Shifts of {NameOf(_users, feed.SubjectId)}"
			: $"Shifts of the group {_groups.FirstOrDefault(group => group.Id == feed.SubjectId)?.GroupName ?? "that cannot be shown"}";

	private async Task CreateAsync()
	{
		// Without the managing right a feed is of the caller, whatever else was chosen.
		string kind = _canManage ? _kind : USER;
		Guid subject = _canManage && Guid.TryParse(_subject, out Guid chosen) ? chosen : _me ?? Guid.Empty;

		if (Busy || subject == Guid.Empty)
		{
			return;
		}

		Address = null;
		ApiResponse<CreatedCalendarFeedResponse>? created = null;
		bool done = await ChangeAsync(
			async () => created = await Client.CreateCalendarFeedAsync(new CreateCalendarFeedRequest { SubjectKind = kind, SubjectId = subject }, Lifetime).ConfigureAwait(false),
			"The feed is created.").ConfigureAwait(true);

		if (done && !Lifetime.IsCancellationRequested)
		{
			Address = created?.Content?.Address.AbsoluteUri;
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task RevokeAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.RevokeCalendarFeedAsync(id, Lifetime), "The feed is revoked.").ConfigureAwait(true))
		{
			await LoadAsync().ConfigureAwait(true);
		}
	}
}
