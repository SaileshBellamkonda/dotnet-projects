// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.CustomSteps;

/// <summary>The two assignment groups of the sample.</summary>
/// <param name="Staffed">A group with two people on shift.</param>
/// <param name="Unstaffed">A group with nobody on shift.</param>
internal sealed record SampleGroups(Guid Staffed, Guid Unstaffed);

/// <summary>The rota of the sample.</summary>
internal static class SampleRota
{
	/// <summary>Writes the rota, or finds the one a given database already has.</summary>
	/// <param name="data">The data operations.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the two assignment groups.</returns>
	public static async Task<SampleGroups> SeedAsync(IOpsRotaPlusDataOperations data, CancellationToken cancellationToken = default)
	{
		if (await data.GetAssignmentGroupByExternalIdAsync("steps-staffed", cancellationToken).ConfigureAwait(false) is { } staffed
			&& await data.GetAssignmentGroupByExternalIdAsync("steps-unstaffed", cancellationToken).ConfigureAwait(false) is { } unstaffed)
		{
			return new SampleGroups(staffed.Id, unstaffed.Id);
		}

		Guid queue = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = "steps-staffed", GroupName = "Payments on call" }, cancellationToken).ConfigureAwait(false);
		Guid empty = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = "steps-unstaffed", GroupName = "Nobody on call" }, cancellationToken).ConfigureAwait(false);

		// Both on shift at the same priority, so that they take turns.
		await AddOnShiftAsync("steps-asha", "Asha Rao", "+15555550101").ConfigureAwait(false);
		await AddOnShiftAsync("steps-ben", "Ben Okafor", "+15555550102").ConfigureAwait(false);

		return new SampleGroups(queue, empty);

		async Task AddOnShiftAsync(string userId, string name, string phone)
		{
			Guid user = await data.CreateUserAsync(
				new UserCreateRequest { UserId = userId, FullName = name, Email = $"{userId}@example.invalid", Phone = phone },
				cancellationToken).ConfigureAwait(false);
			await data.CreateShiftRosterAsync(
				new ShiftRosterCreateRequest
				{
					AssignmentGroupId = queue,
					UserId = user,
					StartTime = DateTime.UtcNow.AddHours(-1),
					EndTime = DateTime.UtcNow.AddDays(7),
				},
				cancellationToken).ConfigureAwait(false);
		}
	}
}
