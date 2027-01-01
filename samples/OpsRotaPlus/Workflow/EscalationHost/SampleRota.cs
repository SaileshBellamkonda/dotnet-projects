// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow.EscalationHost;

/// <summary>The rota of the sample: who is on call, and what happens to an alert nobody acknowledges.</summary>
internal static class SampleRota
{
	/// <summary>The external id of the assignment group of the sample.</summary>
	public const string ASSIGNMENT_GROUP = "escalation-sample";

	/// <summary>The phone number of the person on call.</summary>
	public const string ON_CALL_PHONE = "+15555550101";

	/// <summary>The chat channel of the team.</summary>
	public const string TEAM_CHANNEL = "#platform-oncall";

	/// <summary>Writes the rota, once: a database that has the assignment group is left as it is.</summary>
	/// <param name="data">The data operations.</param>
	/// <param name="levelDelaySeconds">How long each level waits before it is notified.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the rota is there.</returns>
	public static async Task SeedAsync(IOpsRotaPlusDataOperations data, int levelDelaySeconds, CancellationToken cancellationToken = default)
	{
		if (await data.GetAssignmentGroupByExternalIdAsync(ASSIGNMENT_GROUP, cancellationToken).ConfigureAwait(false) is not null)
		{
			return;
		}

		Guid asha = await AddPersonAsync("escalation-asha", "Asha Rao", ON_CALL_PHONE).ConfigureAwait(false);
		Guid ben = await AddPersonAsync("escalation-ben", "Ben Okafor", "+15555550102").ConfigureAwait(false);

		// A group with a chat channel of its own gets one post there, and its members nothing else.
		Guid team = await data.CreateGroupAsync(
			new GroupCreateRequest { Name = "Escalation sample team", Metadata = new JsonObject { ["slackChannelId"] = TEAM_CHANNEL } },
			cancellationToken).ConfigureAwait(false);
		await data.AddUserToGroupAsync(asha, team, cancellationToken).ConfigureAwait(false);
		await data.AddUserToGroupAsync(ben, team, cancellationToken).ConfigureAwait(false);

		Guid queue = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = ASSIGNMENT_GROUP, GroupName = "Escalation sample" }, cancellationToken).ConfigureAwait(false);
		await data.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest
			{
				AssignmentGroupId = queue,
				UserId = asha,
				StartTime = DateTime.UtcNow.AddHours(-1),
				EndTime = DateTime.UtcNow.AddDays(7),
			},
			cancellationToken).ConfigureAwait(false);

		// Level 1 texts whoever is on call; level 2 posts to the team.
		await data.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest
			{
				AssignmentGroupId = queue,
				Level = 1,
				DelaySeconds = levelDelaySeconds,
				TargetOnCall = true,
				NotificationType = NotificationType.Sms,
			},
			cancellationToken).ConfigureAwait(false);
		await data.CreateEscalationMatrixAsync(
			new EscalationMatrixCreateRequest
			{
				AssignmentGroupId = queue,
				Level = 2,
				DelaySeconds = levelDelaySeconds,
				TargetGroupId = team,
				NotificationType = NotificationType.Slack,
			},
			cancellationToken).ConfigureAwait(false);

		Task<Guid> AddPersonAsync(string userId, string name, string phone) => data.CreateUserAsync(
			new UserCreateRequest { UserId = userId, FullName = name, Email = $"{userId}@example.invalid", Phone = phone }, cancellationToken);
	}
}
