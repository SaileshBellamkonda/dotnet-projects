// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Components;

/// <summary>Manages groups of people and who is in them.</summary>
public sealed partial class GroupsSection
{
	private IReadOnlyList<GroupResponse>? _groups;

	private IReadOnlyList<UserResponse>? _members;

	private IReadOnlyList<(Guid Id, string Name)> _people = [];

	private Guid? _shown;

	private bool _canManage;

	private bool _failed;

	private HttpStatusCode? _status;

	private Guid? _editing;

	private string? _name;

	private string? _description;

	private string? _choice;

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_canManage = await MayAsync(OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(true);
		await LoadAsync().ConfigureAwait(true);
	}

	private async Task LoadAsync()
	{
		_failed = false;
		(IReadOnlyList<GroupResponse>? groups, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (groups is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_groups = [.. groups.Where(static group => group.IsActive).OrderBy(static group => group.Name, StringComparer.OrdinalIgnoreCase)];
	}

	private async Task ShowMembersAsync(Guid id)
	{
		(_shown, _members, _choice, Notice) = (id, null, null, null);

		// Read when asked for, so that a user added on this page can be chosen.
		Dictionary<Guid, string> users = await ReadUserNamesAsync().ConfigureAwait(true);
		_people = [.. users.Select(static user => (user.Key, user.Value)).OrderBy(static person => person.Value, StringComparer.OrdinalIgnoreCase)];

		await ReadMembersAsync(id).ConfigureAwait(true);
	}

	private async Task ReadMembersAsync(Guid id)
	{
		(IReadOnlyList<UserResponse>? members, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListGroupUsersAsync(id, skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		// The answer for a group that is no longer shown is dropped.
		if (_shown != id)
		{
			return;
		}

		_members = members;

		if (members is null)
		{
			Notice = ApiCall.Describe(status);
		}
	}

	private async Task AddMemberAsync()
	{
		if (_shown is not { } group || !Guid.TryParse(_choice, out Guid user))
		{
			Notice = "Choose a person.";
			return;
		}

		if (await ChangeAsync(() => Client.AddGroupUserAsync(group, user, Lifetime), "The person is added.").ConfigureAwait(true))
		{
			_choice = null;
			await ReadMembersAsync(group).ConfigureAwait(true);
		}
	}

	private async Task RemoveMemberAsync(Guid user)
	{
		if (_shown is { } group && await ChangeAsync(() => Client.RemoveGroupUserAsync(group, user, Lifetime), "The person is taken out.").ConfigureAwait(true))
		{
			await ReadMembersAsync(group).ConfigureAwait(true);
		}
	}

	private void Edit(GroupResponse group)
	{
		(_editing, _name, _description) = (group.Id, group.Name, group.Description);
		Notice = null;
	}

	private void Clear() => (_editing, _name, _description) = (null, null, null);

	private async Task SaveAsync()
	{
		if (string.IsNullOrWhiteSpace(_name))
		{
			Notice = "Give the group a name.";
			return;
		}

		string name = _name.Trim();
		string? description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim();
		bool saved = _editing is { } id
			? await ChangeAsync(
				() => Client.UpdateGroupAsync(id, new UpdateGroupRequest { Name = name, Description = description, ClearDescription = description is null }, Lifetime),
				"The group is changed.").ConfigureAwait(true)
			: await ChangeAsync(
				async () => await Client.CreateGroupAsync(new CreateGroupRequest { Name = name, Description = description, IsActive = true }, Lifetime).ConfigureAwait(false),
				"The group is added.").ConfigureAwait(true);

		if (saved)
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task DeactivateAsync(GroupResponse group)
	{
		if (await ChangeAsync(
			() => Client.UpdateGroupAsync(group.Id, new UpdateGroupRequest { IsActive = false }, Lifetime),
			$"{group.Name} is switched off. The id to switch the group on again by the API is {group.Id}.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task DeleteAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.DeleteGroupAsync(id, Lifetime), "The group is deleted.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}
}
