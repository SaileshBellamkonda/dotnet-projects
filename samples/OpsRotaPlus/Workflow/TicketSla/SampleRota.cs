// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.TicketSla;

/// <summary>The assignment group of the sample and the person on call in it.</summary>
/// <param name="AssignmentGroupId">The group.</param>
/// <param name="OnCallUserId">The person.</param>
internal sealed record SampleShift(Guid AssignmentGroupId, Guid OnCallUserId);

/// <summary>The rota of the sample.</summary>
internal static class SampleRota
{
	/// <summary>The phone number of the person on call.</summary>
	public const string ON_CALL_PHONE = "+15555550101";

	private const string ASSIGNMENT_GROUP = "ticket-sample";

	private const string USER = "ticket-asha";

	/// <summary>Writes the rota, or finds the one a given database already has.</summary>
	/// <param name="data">The data operations.</param>
	/// <param name="levelDelaySeconds">How long the level waits before it is notified.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the group and the person.</returns>
	public static async Task<SampleShift> SeedAsync(IOpsRotaPlusDataOperations data, int levelDelaySeconds, CancellationToken cancellationToken = default)
	{
		if (await data.GetAssignmentGroupByExternalIdAsync(ASSIGNMENT_GROUP, cancellationToken).ConfigureAwait(false) is { } existing)
		{
			User asha = (await data.GetUserByExternalIdAsync(USER, cancellationToken).ConfigureAwait(false))!;
			return new SampleShift(existing.Id, asha.Id);
		}

		Guid user = await data.CreateUserAsync(
			new UserCreateRequest { UserId = USER, FullName = "Asha Rao", Email = $"{USER}@example.invalid", Phone = ON_CALL_PHONE },
			cancellationToken).ConfigureAwait(false);
		Guid group = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = ASSIGNMENT_GROUP, GroupName = "Service desk" }, cancellationToken).ConfigureAwait(false);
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

		return new SampleShift(group, user);
	}
}
