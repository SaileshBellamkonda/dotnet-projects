// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// The steps that send and that check what was sent.
internal sealed partial class OpsRotaPlusEscalationSteps
{
	// The fallback group can be large, and its pages share the time limit of one step attempt.
	private const int FALLBACK_PARALLELISM = 8;

	/// <inheritdoc/>
	/// <remarks>
	/// A send that the provider does not accept throws, so that the retry policy of the step applies; only an accepted one
	/// is marked sent.
	/// </remarks>
	public async Task<NotifyRecipientResultV1> NotifyRecipientAsync(NotifyRecipientRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false);

		if (alert is null)
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.Superseded, null);
		}

		if (alert.Status != AlertStatus.Open)
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.AlertClosed, null);
		}

		AlertNotificationKey key = new()
		{
			AlertId = alert.Id,
			UserId = request.UserId,
			Channel = request.Channel,
			Occurrence = new NotificationOccurrence
			{
				RunNumber = request.RunNumber,
				PlanNumber = request.PlanNumber,
				Repeat = request.Repeat,
				Level = request.Level,
				Purpose = AlertNotificationPurpose.Page,
			},
		};

		return await PageAsync(alert, key, context?.StepName, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every send is tried before the step fails for one that did not work, and a retry sends only those again. An event
	/// records that nobody was reached.
	/// </remarks>
	public async Task<NotifyFallbackResultV1> NotifyFallbackAsync(NotifyFallbackRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await alerts.GetAsync(request.AlertId, cancellationToken).ConfigureAwait(false);

		// Not tied to the run number: a newer run must not take the last page of an alert away.
		if (alert is null || alert.Status is not (AlertStatus.Open or AlertStatus.Unacknowledged))
		{
			return new NotifyFallbackResultV1(0);
		}

		List<AlertNotificationKey> keys = await FallbackKeysAsync(request, cancellationToken).ConfigureAwait(false);
		ConcurrentQueue<NotificationFailedException> failures = [];
		int notified = 0;

		await Parallel.ForEachAsync(
			keys,
			new ParallelOptions { MaxDegreeOfParallelism = FALLBACK_PARALLELISM, CancellationToken = cancellationToken },
			async (key, token) =>
			{
				try
				{
					NotifyRecipientResultV1 result = await PageAsync(alert, key, context?.StepName, token).ConfigureAwait(false);

					if (result.Outcome is AlertNotificationOutcome.Sent or AlertNotificationOutcome.Duplicate)
					{
						Interlocked.Increment(ref notified);
					}
				}
				catch (NotificationFailedException failure)
				{
					failures.Enqueue(failure);
				}
			}).ConfigureAwait(false);

		if (notified == 0)
		{
			await AppendAsync(request.AlertId, request.RunNumber, AlertEventKind.FallbackUnreached, null, cancellationToken).ConfigureAwait(false);
		}

		return failures.TryPeek(out NotificationFailedException? first)
			? throw new NotificationFailedException(string.Create(
				CultureInfo.InvariantCulture,
				$"{failures.Count} of {keys.Count} fallback pages failed. First: {first.Message}"))
			: new NotifyFallbackResultV1(notified);
	}

	/// <inheritdoc/>
	public async Task<DeliveryOutcomeV1> CheckDeliveryAsync(CheckDeliveryRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false) is null
			? DeliveryOutcomeV1.Superseded
			: await sender.CheckAsync(request.Channel, request.ProviderMessageId, request.UserId, cancellationToken).ConfigureAwait(false);
	}

	private async Task<List<AlertNotificationKey>> FallbackKeysAsync(NotifyFallbackRequestV1 request, CancellationToken cancellationToken)
	{
		if (options.Value.FallbackGroupId is not Guid groupId)
		{
			return [];
		}

		IReadOnlyList<User> members = await data.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
		NotificationOccurrence occurrence = new()
		{
			RunNumber = request.RunNumber,
			PlanNumber = request.PlanNumber,
			Repeat = 0,
			Level = 0,
			Purpose = AlertNotificationPurpose.Fallback,
		};

		return [.. members
			.Where(member => member.IsActive)
			.Select(member => member.Id)
			.Order()
			.Take(options.Value.MaxRecipientsPerLevel)
			.SelectMany(userId => options.Value.FallbackChannels
				.Distinct()
				.Select(channel => new AlertNotificationKey { AlertId = request.AlertId, UserId = userId, Channel = channel, Occurrence = occurrence }))];
	}

	// Looks the address up before the claim, so that a user who cannot be reached leaves no pending row.
	private async Task<NotifyRecipientResultV1> PageAsync(Alert alert, AlertNotificationKey key, string? stepName, CancellationToken cancellationToken)
	{
		if (!sender.IsConfigured(key.Channel))
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.ChannelNotConfigured, null);
		}

		string? address = await sender.ResolveAsync(key.UserId, key.Channel, cancellationToken).ConfigureAwait(false);

		if (address is null)
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.NoAddress, null);
		}

		if (!await alerts.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(false))
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.Duplicate, null);
		}

		// A host composer sees the user id, and its failure text is as little to be trusted as a provider's.
		AlertMessage message = await NotificationCall.RunAsync(
			$"{key.Channel} message composer {composer.GetType().Name}",
			$"user {key.UserId}",
			() => composer.ComposeAsync(alert, key.Occurrence.Level, key.UserId, key.Channel, key.Occurrence.Purpose, cancellationToken),
			cancellationToken).ConfigureAwait(false);
		string? messageId = await sender.SendAsync(key.Channel, address, key.UserId, alert.Id, message, stepName, cancellationToken).ConfigureAwait(false);
		await alerts.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(false);

		return new NotifyRecipientResultV1(AlertNotificationOutcome.Sent, messageId);
	}
}
