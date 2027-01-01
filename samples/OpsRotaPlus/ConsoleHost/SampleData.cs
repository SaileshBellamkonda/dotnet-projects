// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.ConsoleHost;

/// <summary>What the screens show on a first start.</summary>
internal static class SampleData
{
	/// <summary>Writes the rota, once: a database that already knows the developer is left as it is.</summary>
	/// <param name="data">The data operations.</param>
	/// <param name="now">The moment the shifts start around, in UTC.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the rota is there.</returns>
	public static async Task SeedAsync(IOpsRotaPlusDataOperations data, DateTime now, CancellationToken cancellationToken = default)
	{
		if (await data.GetUserByExternalIdAsync(DevelopmentAccess.USER_ID, cancellationToken).ConfigureAwait(false) is not null)
		{
			return;
		}

		Guid developer = await AddPersonAsync(DevelopmentAccess.USER_ID, "Developer").ConfigureAwait(false);
		Guid asha = await AddPersonAsync("asha", "Asha Rao").ConfigureAwait(false);
		Guid ben = await AddPersonAsync("ben", "Ben Okafor").ConfigureAwait(false);

		Guid team = await data.CreateGroupAsync(new GroupCreateRequest { Name = "Platform team" }, cancellationToken).ConfigureAwait(false);
		foreach (Guid person in (Guid[])[developer, asha, ben])
		{
			await data.AddUserToGroupAsync(person, team, cancellationToken).ConfigureAwait(false);
		}

		Guid queue = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = "platform", GroupName = "Platform on call" }, cancellationToken).ConfigureAwait(false);

		// The developer is on call now, so that there is a shift of one's own to hand over, and the others follow.
		DateTime start = now.AddHours(-1);
		Guid[] order = [developer, asha, ben, developer, asha, ben, developer];
		for (int day = 0; day < order.Length; day++)
		{
			await data.CreateShiftRosterAsync(
				new ShiftRosterCreateRequest
				{
					AssignmentGroupId = queue,
					UserId = order[day],
					StartTime = start.AddDays(day),
					EndTime = start.AddDays(day + 1),
				},
				cancellationToken).ConfigureAwait(false);
		}

		Task<Guid> AddPersonAsync(string userId, string name) => data.CreateUserAsync(
			new UserCreateRequest { UserId = userId, FullName = name, Email = $"{userId}@example.invalid" }, cancellationToken);
	}
}
