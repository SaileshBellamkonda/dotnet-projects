// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Lists, adds, changes and removes SLA targets.</summary>
public sealed partial class SlaTargetPage
{
	private const int MAX_WARN_PERCENT = 99;

	private static readonly string[] _severities = ["Critical", "High", "Medium", "Low"];

	private IReadOnlyList<AssignmentGroupResponse> _groups = [];

	private IReadOnlyList<SlaTargetResponse>? _targets;

	private bool _canManage;

	private bool _failed;

	private HttpStatusCode? _status;

	private Guid? _editing;

	private string? _group;

	private string _severity = "Critical";

	private string? _minutes;

	private string? _percent;

	private bool _active = true;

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
		IReadOnlyList<SlaTargetResponse>? targets = null;

		if (groups is not null)
		{
			(targets, status) = await ApiCall.ReadAllAsync(
				(skip, take) => Client.ListSlaTargetsAsync(assignmentGroupId: null, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		}

		if (groups is null || targets is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_groups = [.. groups.OrderBy(static group => group.GroupName, StringComparer.OrdinalIgnoreCase)];
		_targets = [.. targets.OrderBy(target => GroupName(target.AssignmentGroupId), StringComparer.OrdinalIgnoreCase)
			.ThenBy(static target => Array.IndexOf(_severities, target.Severity))];
		_group ??= _groups.FirstOrDefault(static group => group.IsActive)?.Id.ToString();
	}

	private string GroupName(Guid id) => _groups.FirstOrDefault(group => group.Id == id)?.GroupName ?? "A group that cannot be shown";

	private void Edit(SlaTargetResponse target)
	{
		_editing = target.Id;
		_group = target.AssignmentGroupId.ToString();
		_severity = target.Severity;
		_minutes = target.ResolveMinutes.ToString(CultureInfo.InvariantCulture);
		_percent = target.WarnPercent?.ToString(CultureInfo.InvariantCulture);
		_active = target.IsActive;
		Notice = null;
	}

	private void Clear() => (_editing, _minutes, _percent, _active) = (null, null, null, true);

	private async Task SaveAsync()
	{
		if (!int.TryParse(_minutes, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) || minutes < 1)
		{
			Notice = "Minutes to resolve are a whole number of at least 1.";
			return;
		}

		int? percent = null;

		if (!string.IsNullOrWhiteSpace(_percent))
		{
			if (!int.TryParse(_percent, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value is < 1 or > MAX_WARN_PERCENT)
			{
				Notice = "The warning is a whole number from 1 to 99.";
				return;
			}

			percent = value;
		}

		if (!Guid.TryParse(_group, out Guid group))
		{
			Notice = "Choose an assignment group.";
			return;
		}

		bool saved = _editing is { } id
			? await ChangeAsync(
				() => Client.UpdateSlaTargetAsync(
					id,
					new UpdateSlaTargetRequest { ResolveMinutes = minutes, WarnPercent = percent, ClearWarnPercent = percent is null, IsActive = _active },
					Lifetime),
				"The target is changed.").ConfigureAwait(true)
			: await ChangeAsync(
				async () => await Client.CreateSlaTargetAsync(
					new CreateSlaTargetRequest { AssignmentGroupId = group, Severity = _severity, ResolveMinutes = minutes, WarnPercent = percent, IsActive = _active },
					Lifetime).ConfigureAwait(false),
				"The target is added.").ConfigureAwait(true);

		if (saved)
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task RemoveAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.DeleteSlaTargetAsync(id, Lifetime), "The target is removed.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}
}
