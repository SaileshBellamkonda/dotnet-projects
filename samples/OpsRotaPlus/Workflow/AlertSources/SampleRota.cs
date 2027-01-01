// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.AlertSources;

/// <summary>The two assignment groups the alerts are routed to.</summary>
/// <param name="Platform">The group of an alert that no rule matches.</param>
/// <param name="Database">The group of the database team.</param>
internal sealed record SampleGroups(Guid Platform, Guid Database);

/// <summary>The rota of the sample.</summary>
internal static class SampleRota
{
	/// <summary>The phone number on call for the platform.</summary>
	public const string PLATFORM_PHONE = "+15555550101";

	/// <summary>The phone number on call for the databases.</summary>
	public const string DATABASE_PHONE = "+15555550102";

	/// <summary>Writes the rota, or finds the one a given database already has.</summary>
	/// <param name="data">The data operations.</param>
	/// <param name="levelDelaySeconds">How long the level waits before it is notified.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the two assignment groups.</returns>
	public static async Task<SampleGroups> SeedAsync(IOpsRotaPlusDataOperations data, int levelDelaySeconds, CancellationToken cancellationToken = default)
	{
		Guid platform = await GroupAsync("sources-platform", "Platform on call", "sources-asha", "Asha Rao", PLATFORM_PHONE).ConfigureAwait(false);
		Guid database = await GroupAsync("sources-database", "Database on call", "sources-ben", "Ben Okafor", DATABASE_PHONE).ConfigureAwait(false);
		return new SampleGroups(platform, database);

		// An assignment group with one person on shift for a week, who is texted when an alert is not acknowledged.
		async Task<Guid> GroupAsync(string externalId, string name, string userId, string fullName, string phone)
		{
			if (await data.GetAssignmentGroupByExternalIdAsync(externalId, cancellationToken).ConfigureAwait(false) is { } existing)
			{
				return existing.Id;
			}

			Guid user = await data.CreateUserAsync(
				new UserCreateRequest { UserId = userId, FullName = fullName, Email = $"{userId}@example.invalid", Phone = phone },
				cancellationToken).ConfigureAwait(false);
			Guid group = await data.CreateAssignmentGroupAsync(
				new AssignmentGroupCreateRequest { GroupId = externalId, GroupName = name }, cancellationToken).ConfigureAwait(false);
			await data.CreateShiftRosterAsync(
				new ShiftRosterCreateRequest
				{
					AssignmentGroupId = group,
					UserId = user,
					StartTime = DateTime.UtcNow.AddHours(-1),
					EndTime = DateTime.UtcNow.AddDays(7),
				},
				cancellationToken).ConfigureAwait(false);
			await data.CreateEscalationMatrixAsync(
				new EscalationMatrixCreateRequest
				{
					AssignmentGroupId = group,
					Level = 1,
					DelaySeconds = levelDelaySeconds,
					TargetOnCall = true,
					NotificationType = NotificationType.Sms,
				},
				cancellationToken).ConfigureAwait(false);

			return group;
		}
	}
}
