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

/// <summary>Shows one alert with its deadline and history, and offers the actions the user may take on it.</summary>
public sealed partial class AlertDetailPage
{
	private const string LABELS = "labels";

	private const string ANNOTATIONS = "annotations";

	private const string MEMBERS = "members";

	private AlertDetailsResponse? _details;

	private Dictionary<Guid, string> _users = [];

	private Dictionary<Guid, string> _groupNames = [];

	private IReadOnlyList<(Guid Id, string Name)> _targets = [];

	private Guid? _loaded;

	private bool _canRespond;

	private bool _canManage;

	private bool _busy;

	private bool _failed;

	private HttpStatusCode? _status;

	private string? _notice;

	private string? _target;

	private string? _ticket;

	/// <summary>Gets or sets the id of the alert, from the route.</summary>
	[Parameter]
	public Guid Id { get; set; }

	[Inject]
	private OpsRotaPlusPermissionProvider Permissions { get; set; } = default!;

	/// <inheritdoc/>
	protected override async Task OnParametersSetAsync()
	{
		if (_loaded == Id)
		{
			return;
		}

		_loaded = Id;
		(_details, _notice, _target, _ticket) = (null, null, null, null);

		_canRespond = await Permissions.IsGrantedAsync(OpsRotaPlusApiPolicyNames.RESPOND, Lifetime).ConfigureAwait(true);
		_canManage = await Permissions.IsGrantedAsync(OpsRotaPlusApiPolicyNames.MANAGE, Lifetime).ConfigureAwait(true);

		(IReadOnlyList<AssignmentGroupResponse>? groups, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		_groupNames = groups?.ToDictionary(static group => group.Id, static group => group.GroupName) ?? [];
		_targets = [.. (groups ?? []).Where(static group => group.IsActive)
			.OrderBy(static group => group.GroupName, StringComparer.OrdinalIgnoreCase)
			.Select(static group => (group.Id, group.GroupName))];
		_users = await ReadUserNamesAsync().ConfigureAwait(true);

		await LoadAsync().ConfigureAwait(true);
	}

	// What a monitoring system sent besides the parts the screen shows on their own.
	private static IReadOnlyList<KeyValuePair<string, string>> Details(JsonObject data)
		=> [.. AlertContent.Pairs(data).Where(static pair => pair.Key is not (LABELS or ANNOTATIONS or MEMBERS))];

	private async Task LoadAsync()
	{
		_failed = false;
		ApiResponse<AlertDetailsResponse>? response = await ApiCall.TrySendAsync(
			() => Client.GetAlertAsync(Id, Lifetime), Lifetime).ConfigureAwait(true);

		if (response is { IsSuccessStatusCode: true, Content: { } details })
		{
			_details = details;
			return;
		}

		(_failed, _status) = (true, response?.StatusCode);

		if (response?.StatusCode == HttpStatusCode.NotFound)
		{
			_details = null;
		}
		else if (_details is not null)
		{
			_notice = $"{_notice} The alert could not be read again and may be out of date.".TrimStart();
		}
	}

	private Task AcknowledgeAsync()
		=> RunAsync(async () => await Client.AcknowledgeAlertAsync(Id, Lifetime).ConfigureAwait(false), "The alert is acknowledged.");

	private Task ResolveAsync()
		=> RunAsync(async () => await Client.ResolveAlertAsync(Id, Lifetime).ConfigureAwait(false), "The alert is resolved.");

	private Task RefreshDeadlineAsync()
		=> RunAsync(() => Client.RefreshAlertDeadlineAsync(Id, Lifetime), "The deadline is read again.");

	private Task ReassignAsync()
		=> Guid.TryParse(_target, out Guid group)
			? RunAsync(() => Client.ReassignAlertAsync(Id, new ReassignAlertRequest { AssignmentGroupId = group }, Lifetime), "The alert is reassigned.")
			: Task.CompletedTask;

	private Task LinkTicketAsync()
		=> _ticket?.Trim() is { Length: > 0 } ticket
			? RunAsync(() => Client.LinkAlertTicketAsync(Id, new LinkTicketRequest { TicketReference = ticket }, Lifetime), "The ticket is linked.")
			: Task.CompletedTask;

	private async Task RunAsync(Func<Task<IApiResponse>> action, string done)
	{
		// A second click can arrive before the disabled button is drawn.
		if (_busy)
		{
			return;
		}

		_busy = true;
		_notice = null;
		IApiResponse? response = await ApiCall.TrySendAsync(action, Lifetime).ConfigureAwait(true);

		_notice = response switch
		{
			{ IsSuccessStatusCode: true } => done,
			{ StatusCode: HttpStatusCode.Conflict } => "The alert changed in the meantime, so nothing was done. This is how it is now.",
			null => ApiCall.Describe(status: null),
			_ => ApiCall.Describe(response.StatusCode),
		};

		if (response is { IsSuccessStatusCode: true } or { StatusCode: HttpStatusCode.Conflict or HttpStatusCode.NotFound })
		{
			(_target, _ticket) = (null, null);
			await LoadAsync().ConfigureAwait(true);
		}

		_busy = false;
	}
}
