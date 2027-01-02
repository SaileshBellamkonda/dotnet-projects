// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Edits the escalation levels of an assignment group.</summary>
public sealed partial class EscalationLevelPage
{
	private const string NOTIFY = "Notify";

	private const string USER = "user";

	private const string GROUP = "group";

	private const string ON_CALL = "oncall";

	private static readonly string[] _channels = ["Email", "Sms", "PhoneCall", "PushNotification", "Webhook", "Slack", "MicrosoftTeams"];

	private IReadOnlyList<AssignmentGroupResponse>? _groups;

	private IReadOnlyList<GroupResponse> _peopleGroups = [];

	private IReadOnlyList<(Guid Id, string Name)> _people = [];

	private Dictionary<Guid, string> _users = [];

	private IReadOnlyList<EscalationLevelResponse>? _levels;

	private Guid _group;

	private bool _canManage;

	private bool _failed;

	private HttpStatusCode? _status;

	private Guid? _editing;

	private string? _number;

	private string? _delay;

	private string _action = NOTIFY;

	private string _kind = USER;

	private string? _user;

	private string? _targetGroup;

	private string? _channel;

	private string? _conditions;

	private bool _active = true;

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_canManage = await MayAsync(OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(true);
		_users = await ReadUserNamesAsync().ConfigureAwait(true);
		_people = [.. _users.Select(static user => (user.Key, user.Value)).OrderBy(static person => person.Value, StringComparer.OrdinalIgnoreCase)];

		(IReadOnlyList<GroupResponse>? peopleGroups, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		_peopleGroups = peopleGroups ?? [];

		await LoadAsync().ConfigureAwait(true);
	}

	private async Task LoadAsync()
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

		(IReadOnlyList<EscalationLevelResponse>? levels, HttpStatusCode? levelStatus) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListEscalationLevelsAsync(_group, skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (levels is null)
		{
			(_failed, _status) = (true, levelStatus);
			return;
		}

		_levels = [.. levels.OrderBy(static level => level.Level)];
	}

	private Task ChooseGroupAsync(ChangeEventArgs args)
	{
		if (Guid.TryParse(args.Value as string, out Guid group))
		{
			(_group, _levels, Notice) = (group, null, null);
			Clear();
		}

		return LoadAsync();
	}

	// Another action means another kind of target: only a group takes an alert over.
	private void ChooseAction(ChangeEventArgs args)
	{
		_action = args.Value as string ?? NOTIFY;
		_targetGroup = null;

		if (_action != NOTIFY)
		{
			_kind = GROUP;
		}
	}

	private string Target(EscalationLevelResponse level)
	{
		if (level.TargetOnCall)
		{
			return "whoever is on call";
		}

		if (level.TargetUserId is { } user)
		{
			return NameOf(_users, user);
		}

		string? name = level.Action == NOTIFY
			? _peopleGroups.FirstOrDefault(group => group.Id == level.TargetGroupId)?.Name
			: _groups?.FirstOrDefault(group => group.Id == level.TargetGroupId)?.GroupName;

		return name ?? "a group that cannot be shown";
	}

	private void Edit(EscalationLevelResponse level)
	{
		_editing = level.Id;
		_number = level.Level.ToString(CultureInfo.InvariantCulture);
		_delay = level.DelaySeconds.ToString(CultureInfo.InvariantCulture);
		_action = level.Action;
		_kind = level.TargetOnCall ? ON_CALL : level.TargetUserId is null ? GROUP : USER;
		_user = level.TargetUserId?.ToString();
		_targetGroup = level.TargetGroupId?.ToString();
		_channel = level.NotificationType;
		_conditions = level.Conditions.ToJsonString();
		_active = level.IsActive;
		Notice = null;
	}

	private void Clear()
	{
		(_editing, _number, _delay, _user, _targetGroup, _channel, _conditions) = (null, null, null, null, null, null, null);
		(_action, _kind, _active) = (NOTIFY, USER, true);
	}

	private async Task SaveAsync()
	{
		if (!TryReadPositive(_number, out int number) || !TryReadPositive(_delay, out int delay))
		{
			Notice = "The level and the delay are whole numbers of at least 1.";
			return;
		}

		Guid? user = _kind == USER && Guid.TryParse(_user, out Guid chosenUser) ? chosenUser : null;
		Guid? targetGroup = _kind == GROUP && Guid.TryParse(_targetGroup, out Guid chosenGroup) ? chosenGroup : null;
		bool onCall = _kind == ON_CALL;

		if (user is null && targetGroup is null && !onCall)
		{
			Notice = "Choose the target.";
			return;
		}

		string? channel = _action == NOTIFY && !string.IsNullOrEmpty(_channel) ? _channel : null;

		if (_action == NOTIFY && channel is null)
		{
			Notice = "Choose the channel to notify by.";
			return;
		}

		if (!JsonText.TryReadObject(_conditions, out JsonObject? conditions))
		{
			Notice = "The condition must be a JSON object.";
			return;
		}

		bool saved = _editing is { } id
			? await ChangeAsync(
				() => Client.UpdateEscalationLevelAsync(
					id,
					new UpdateEscalationLevelRequest
					{
						Level = number,
						DelaySeconds = delay,
						Action = _action,
						TargetUserId = user,
						ClearTargetUserId = user is null,
						TargetGroupId = targetGroup,
						ClearTargetGroupId = targetGroup is null,
						TargetOnCall = onCall,
						NotificationType = channel,
						ClearNotificationType = channel is null,
						Conditions = conditions,
						IsActive = _active
					},
					Lifetime),
				"The level is changed.").ConfigureAwait(true)
			: await ChangeAsync(
				async () => await Client.CreateEscalationLevelAsync(
					new CreateEscalationLevelRequest
					{
						AssignmentGroupId = _group,
						Level = number,
						DelaySeconds = delay,
						Action = _action,
						TargetUserId = user,
						TargetGroupId = targetGroup,
						TargetOnCall = onCall,
						NotificationType = channel,
						Conditions = conditions,
						IsActive = _active
					},
					Lifetime).ConfigureAwait(false),
				"The level is added.").ConfigureAwait(true);

		if (saved)
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task RemoveAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.DeleteEscalationLevelAsync(id, Lifetime), "The level is removed.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private static bool TryReadPositive(string? text, out int value)
		=> int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
}
