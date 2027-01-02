// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Components;

/// <summary>Manages the assignment groups that alerts go to.</summary>
public sealed partial class AssignmentGroupsSection
{
	private IReadOnlyList<AssignmentGroupResponse>? _groups;

	private bool _canManage;

	private bool _failed;

	private HttpStatusCode? _status;

	private Guid? _editing;

	private string? _identifier;

	private string? _name;

	private string? _description;

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_canManage = await MayAsync(OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(true);
		await LoadAsync().ConfigureAwait(true);
	}

	private async Task LoadAsync()
	{
		_failed = false;
		(IReadOnlyList<AssignmentGroupResponse>? groups, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (groups is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_groups = [.. groups.Where(static group => group.IsActive).OrderBy(static group => group.GroupName, StringComparer.OrdinalIgnoreCase)];
	}

	private void Edit(AssignmentGroupResponse group)
	{
		(_editing, _identifier, _name, _description) = (group.Id, group.GroupId, group.GroupName, group.Description);
		Notice = null;
	}

	private void Clear() => (_editing, _identifier, _name, _description) = (null, null, null, null);

	private async Task SaveAsync()
	{
		if (string.IsNullOrWhiteSpace(_identifier) || string.IsNullOrWhiteSpace(_name))
		{
			Notice = "Give the identifier and the name.";
			return;
		}

		string identifier = _identifier.Trim();
		string name = _name.Trim();
		string? description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim();
		bool saved = _editing is { } id
			? await ChangeAsync(
				() => Client.UpdateAssignmentGroupAsync(
					id,
					new UpdateAssignmentGroupRequest { GroupId = identifier, GroupName = name, Description = description, ClearDescription = description is null },
					Lifetime),
				"The assignment group is changed.").ConfigureAwait(true)
			: await ChangeAsync(
				async () => await Client.CreateAssignmentGroupAsync(
					new CreateAssignmentGroupRequest { GroupId = identifier, GroupName = name, Description = description, IsActive = true },
					Lifetime).ConfigureAwait(false),
				"The assignment group is added.").ConfigureAwait(true);

		if (saved)
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task DeactivateAsync(AssignmentGroupResponse group)
	{
		if (await ChangeAsync(
			() => Client.UpdateAssignmentGroupAsync(group.Id, new UpdateAssignmentGroupRequest { IsActive = false }, Lifetime),
			$"{group.GroupName} is switched off. The id to switch the assignment group on again by the API is {group.Id}.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task DeleteAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.DeleteAssignmentGroupAsync(id, Lifetime), "The assignment group is deleted.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}
}
