// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// The delivery checks, which run beside the levels: a level never waits for them.
internal sealed partial class EscalationRun
{
	private readonly List<Task> _checks = [];

	// Only a text message or call has an id to ask about, and only for a page that this run sent.
	private void StartDeliveryChecks(int level, NotificationType channel, IReadOnlyList<Guid> userIds, NotifyRecipientResultV1?[] results)
	{
		if (_input.DeliveryCheckAfter <= TimeSpan.Zero)
		{
			return;
		}

		for (int index = 0; index < results.Length; index++)
		{
			if (results[index]?.ProviderMessageId is { } messageId)
			{
				_checks.Add(CheckDeliveryAsync(level, userIds[index], channel, messageId));
			}
		}
	}

	private async Task CheckDeliveryAsync(int level, Guid userId, NotificationType channel, string messageId)
	{
		await _context.CreateTimer(_context.CurrentUtcDateTime.Add(_input.DeliveryCheckAfter), true).ConfigureAwait(true);

		DeliveryOutcomeV1 delivery;

		try
		{
			delivery = await _sends
				.CheckDeliveryAsync(new CheckDeliveryRequestV1(_input.AlertId, _input.RunNumber, userId, channel, messageId))
				.ConfigureAwait(true);
		}
		catch (StepFailedException failure)
		{
			LogCheckFailed(failure, _input.AlertId, userId, channel);
			return;
		}

		if (delivery == DeliveryOutcomeV1.Failed)
		{
			_notified--;
			await RecordAsync(
				AlertEventKind.DeliveryFailed,
				string.Create(CultureInfo.InvariantCulture, $"Level {level}, user {userId}, {channel}")).ConfigureAwait(true);
		}
	}

	[LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "The delivery of the page of alert {AlertId} to user {UserId} on {Channel} could not be checked.")]
	private partial void LogCheckFailed(Exception failure, Guid alertId, Guid userId, NotificationType channel);
}
