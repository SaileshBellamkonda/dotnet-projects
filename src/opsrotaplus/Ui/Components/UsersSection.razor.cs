// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Ui.Services;

using Microsoft.AspNetCore.Components;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Components;

/// <summary>Manages the users of the rota.</summary>
public sealed partial class UsersSection
{
	private IReadOnlyList<UserResponse>? _users;

	private IReadOnlyList<string>? _warning;

	private bool _isAdmin;

	private bool _failed;

	private HttpStatusCode? _status;

	private Guid? _editing;

	private string? _userId;

	private string? _name;

	private string? _email;

	private string? _phone;

	[Inject]
	private TimeProvider Clock { get; set; } = default!;

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		_isAdmin = await MayAsync(OpsRotaPlusApiPolicyNames.ADMIN).ConfigureAwait(true);
		await LoadAsync().ConfigureAwait(true);
	}

	private async Task LoadAsync()
	{
		_failed = false;
		(IReadOnlyList<UserResponse>? users, HttpStatusCode? status) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListUsersAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (users is null)
		{
			(_failed, _status) = (true, status);
			return;
		}

		_users = [.. users.Where(static user => user.IsActive).OrderBy(static user => user.FullName ?? user.UserId, StringComparer.OrdinalIgnoreCase)];
	}

	// What still names a person keeps paging nobody after they are switched off, so it is shown before.
	private async Task CheckAsync(Guid id)
	{
		_warning = null;
		DateTimeOffset now = Clock.GetUtcNow();

		(IReadOnlyList<EscalationLevelResponse>? levels, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListEscalationLevelsAsync(assignmentGroupId: null, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		(IReadOnlyList<ShiftResponse>? shifts, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListShiftsAsync(assignmentGroupId: null, id, now, until: null, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		(IReadOnlyList<OverrideResponse>? overrides, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListOverridesAsync(assignmentGroupId: null, now, until: null, includeCancelled: false, skip, take, Lifetime), Lifetime).ConfigureAwait(true);
		(IReadOnlyList<AssignmentGroupResponse>? groups, _) = await ApiCall.ReadAllAsync(
			(skip, take) => Client.ListAssignmentGroupsAsync(skip, take, Lifetime), Lifetime).ConfigureAwait(true);

		if (levels is null || shifts is null || overrides is null)
		{
			_warning = ["What still names this person could not be checked."];
			return;
		}

		List<string> warning =
		[
			.. levels.Where(level => level.TargetUserId == id)
				.Select(level => $"Level {level.Level.ToString(CultureInfo.InvariantCulture)} of {groups?.FirstOrDefault(group => group.Id == level.AssignmentGroupId)?.GroupName ?? "a group"} names this person."),
		];
		int taken = overrides.Count(item => item.UserId == id || item.ReplacedUserId == id);

		if (shifts.Count > 0)
		{
			warning.Add(string.Create(CultureInfo.InvariantCulture, $"This person has {shifts.Count} coming shift(s)."));
		}

		if (taken > 0)
		{
			warning.Add(string.Create(CultureInfo.InvariantCulture, $"This person is part of {taken} coming override(s)."));
		}

		_warning = warning.Count > 0 ? warning : ["No level, coming shift or coming override names this person."];
	}

	private async Task DeactivateAsync(UserResponse user)
	{
		if (await ChangeAsync(
			() => Client.UpdateUserAsync(user.Id, new UpdateUserRequest { IsActive = false }, Lifetime),
			$"{user.FullName ?? user.UserId} is switched off. The id to switch the person on again by the API is {user.Id}.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private async Task DeleteAsync(Guid id)
	{
		if (await ChangeAsync(() => Client.DeleteUserAsync(id, Lifetime), "The user is deleted.").ConfigureAwait(true))
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private void Edit(UserResponse user)
	{
		(_editing, _userId, _name, _email, _phone) = (user.Id, user.UserId, user.FullName, user.Email, user.Phone);
		Notice = null;
	}

	private void Clear() => (_editing, _userId, _name, _email, _phone) = (null, null, null, null, null);

	private async Task SaveAsync()
	{
		string? userId = Given(_userId);
		string? name = Given(_name);
		string? email = Given(_email);
		string? phone = Given(_phone);

		if (userId is null || email is null)
		{
			Notice = "Give the account id and the e-mail address.";
			return;
		}

		bool saved = _editing is { } id
			? await ChangeAsync(
				() => Client.UpdateUserAsync(
					id,
					new UpdateUserRequest { FullName = name, ClearFullName = name is null, Email = email, Phone = phone, ClearPhone = phone is null },
					Lifetime),
				"The user is changed.").ConfigureAwait(true)
			: await ChangeAsync(
				async () => await Client.CreateUserAsync(
					new CreateUserRequest { UserId = userId, FullName = name, Email = email, Phone = phone, IsActive = true },
					Lifetime).ConfigureAwait(false),
				"The user is added.").ConfigureAwait(true);

		if (saved)
		{
			Clear();
			await LoadAsync().ConfigureAwait(true);
		}
	}

	private static string? Given(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
