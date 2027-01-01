// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

namespace GoldBull.OpsRotaPlus.Ui.Pages;

/// <summary>Shows who is on call now for each active assignment group the user may see.</summary>
public sealed partial class OnCallPage
{
	private IReadOnlyList<AssignmentGroupResponse>? _groups;

	private ILookup<Guid, OnCallResponse> _entries = Array.Empty<OnCallResponse>().ToLookup(static entry => entry.AssignmentGroupId);

	private Dictionary<Guid, string> _users = [];

	private HttpStatusCode? _status;

	private bool _failed;

	/// <inheritdoc/>
	protected override Task OnInitializedAsync() => LoadAsync();

	private async Task LoadAsync()
	{
		_failed = false;
		_groups = null;

		(IReadOnlyList<AssignmentGroupResponse>? groups, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		IReadOnlyList<OnCallResponse>? entries = null;

		if (groups is not null)
		{
			(entries, status) = await ApiCall.ReadAllAsync(
				(skip, take) => Client.ListOnCallAsync(at: null, assignmentGroupId: null, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		}

		if (groups is null || entries is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_users = await ReadUserNamesAsync().ConfigureAwait(true);
		_entries = entries.OrderBy(static entry => entry.Priority).ToLookup(static entry => entry.AssignmentGroupId);
		_groups = [.. groups.Where(static group => group.IsActive).OrderBy(static group => group.GroupName, StringComparer.OrdinalIgnoreCase)];
	}
}
