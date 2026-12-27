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
	/// is marked sent. A group without an address of its own on the channel answers that there is no address.
	/// </remarks>
	public async Task<NotifyRecipientResultV1> NotifyRecipientAsync(NotifyRecipientRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.UserId is null == request.GroupId is null)
		{
			throw new ArgumentException("A page names a user or a group, not both and not neither.", nameof(request));
		}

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
			GroupId = request.GroupId,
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
	/// On a channel for which the fallback group has an address of its own it gets one post there; on every other channel
	/// each member is paged. Every send is tried before the step fails for one that did not work, and a retry sends only
	/// those again. An event records that nobody was reached.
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

		PageBatch pages = new(this, alert, context?.StepName);

		if (options.Value.FallbackGroupId is Guid groupId)
		{
			NotificationOccurrence occurrence = new()
			{
				RunNumber = request.RunNumber,
				PlanNumber = request.PlanNumber,
				Repeat = 0,
				Level = 0,
				Purpose = AlertNotificationPurpose.Fallback,
			};
			await PageFallbackGroupAsync(pages, request.AlertId, groupId, occurrence, cancellationToken).ConfigureAwait(false);
		}

		if (pages.Notified == 0)
		{
			await AppendAsync(request.AlertId, request.RunNumber, AlertEventKind.FallbackUnreached, null, cancellationToken).ConfigureAwait(false);
		}

		if (pages.Failures.TryPeek(out NotificationFailedException? first))
		{
			throw new NotificationFailedException(string.Create(
				CultureInfo.InvariantCulture,
				$"{pages.Failures.Count} of {pages.Tried} fallback pages failed. First: {first.Message}"));
		}

		// Only the attempt that succeeds records these, so that the retries of the step do not record them again.
		foreach (string detail in pages.Unreachable.Select(Describe).Order(StringComparer.Ordinal))
		{
			await AppendAsync(request.AlertId, request.RunNumber, AlertEventKind.NotificationFailed, detail, cancellationToken).ConfigureAwait(false);
		}

		return new NotifyFallbackResultV1(pages.Notified);

		static string Describe((AlertNotificationKey Key, string Reason) page)
		{
			string recipient = page.Key.UserId is { } userId ? $"user {userId}" : $"group {page.Key.GroupId}";
			return $"Fallback, {recipient}, {page.Key.Channel}: {page.Reason}";
		}
	}

	// One post on each channel the group has an address for, and a page to each member on the others.
	private async Task PageFallbackGroupAsync(PageBatch pages, Guid alertId, Guid groupId, NotificationOccurrence occurrence, CancellationToken cancellationToken)
	{
		NotificationType[] channels = [.. options.Value.FallbackChannels.Distinct()];

		// The groups first: a channel without a group address is then paged member by member.
		ConcurrentQueue<NotificationType> perMember = new(channels.Where(channel => !EscalationSender.HasGroupChannels(channel)));
		await pages.SendAsync(
			channels
				.Where(EscalationSender.HasGroupChannels)
				.Select(channel => new AlertNotificationKey { AlertId = alertId, GroupId = groupId, Channel = channel, Occurrence = occurrence }),
			withoutAddress: key => perMember.Enqueue(key.Channel),
			cancellationToken).ConfigureAwait(false);

		if (perMember.IsEmpty)
		{
			return;
		}

		IReadOnlyList<User> members = await data.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
		await pages.SendAsync(
			members
				.Where(member => member.IsActive)
				.Select(member => member.Id)
				.Order()
				.Take(options.Value.MaxRecipientsPerLevel)
				.SelectMany(userId => perMember.Select(channel => new AlertNotificationKey { AlertId = alertId, UserId = userId, Channel = channel, Occurrence = occurrence })),
			withoutAddress: null,
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DeliveryOutcomeV1> CheckDeliveryAsync(CheckDeliveryRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false) is null
			? DeliveryOutcomeV1.Superseded
			: await sender.CheckAsync(request.Channel, request.ProviderMessageId, request.UserId, cancellationToken).ConfigureAwait(false);
	}

	// Looks the address up before the claim, so that a user who cannot be reached leaves no pending row.
	private async Task<NotifyRecipientResultV1> PageAsync(Alert alert, AlertNotificationKey key, string? stepName, CancellationToken cancellationToken)
	{
		if (!sender.IsConfigured(key.Channel))
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.ChannelNotConfigured, null);
		}

		string? address = key.UserId is { } userId
			? await sender.ResolveAsync(userId, key.Channel, cancellationToken).ConfigureAwait(false)
			: await sender.ResolveGroupAsync(key.GroupId!.Value, key.Channel, cancellationToken).ConfigureAwait(false);

		if (address is null)
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.NoAddress, null);
		}

		if (!await alerts.ClaimNotificationAsync(key, cancellationToken).ConfigureAwait(false))
		{
			return new NotifyRecipientResultV1(AlertNotificationOutcome.Duplicate, null);
		}

		// A host composer sees the user id, and its failure text is as little to be trusted as a provider's.
		string subject = key.UserId is null ? $"group {key.GroupId}" : $"user {key.UserId}";
		AlertMessage message = await NotificationCall.RunAsync(
			$"{key.Channel} message composer {composer.GetType().Name}",
			subject,
			() => composer.ComposeAsync(alert, key.Occurrence.Level, key.UserId ?? Guid.Empty, key.Channel, key.Occurrence.Purpose, cancellationToken),
			cancellationToken).ConfigureAwait(false);
		string? messageId = await sender.SendAsync(key.Channel, address, subject, alert.Id, message, stepName, cancellationToken).ConfigureAwait(false);
		await alerts.CompleteNotificationAsync(key, cancellationToken).ConfigureAwait(false);

		return new NotifyRecipientResultV1(AlertNotificationOutcome.Sent, messageId);
	}

	// The sends of one page to several recipients, several at a time, with what became of them.
	private sealed class PageBatch(OpsRotaPlusEscalationSteps steps, Alert alert, string? stepName)
	{
		private readonly ConcurrentDictionary<AlertNotificationKey, bool> _sentHere = [];
		private int _notified;
		private int _tried;
		private int _sentBefore;

		public ConcurrentQueue<NotificationFailedException> Failures { get; } = [];

		public int Notified => _notified;

		public int Tried => _tried;

		/// <summary>Gets a value indicating whether these sends are the first of their occasion that went out.</summary>
		public bool FirstSent => !_sentHere.IsEmpty && _sentBefore == 0;

		public ConcurrentQueue<(AlertNotificationKey Key, string Reason)> Unreachable { get; } = [];

		public Task SendAsync(IEnumerable<AlertNotificationKey> keys, Action<AlertNotificationKey>? withoutAddress, CancellationToken cancellationToken)
			=> Parallel.ForEachAsync(
				keys,
				new ParallelOptions { MaxDegreeOfParallelism = FALLBACK_PARALLELISM, CancellationToken = cancellationToken },
				async (key, token) =>
				{
					try
					{
						NotifyRecipientResultV1 result = await steps.PageAsync(alert, key, stepName, token).ConfigureAwait(false);

						// A group without an address is not a page of its own: its members are tried next.
						if (result.Outcome == AlertNotificationOutcome.NoAddress && withoutAddress is not null)
						{
							withoutAddress(key);
							return;
						}

						Interlocked.Increment(ref _tried);

						if (EscalationSender.WhyUnreachable(result.Outcome) is { } reason)
						{
							Unreachable.Enqueue((key, reason));
						}

						if (result.Outcome == AlertNotificationOutcome.Sent)
						{
							_sentHere[key] = true;
						}
						else if (result.Outcome == AlertNotificationOutcome.Duplicate && !_sentHere.ContainsKey(key))
						{
							Interlocked.Increment(ref _sentBefore);
						}

						if (result.Outcome is AlertNotificationOutcome.Sent or AlertNotificationOutcome.Duplicate)
						{
							Interlocked.Increment(ref _notified);
						}
					}
					catch (NotificationFailedException failure)
					{
						Interlocked.Increment(ref _tried);
						Failures.Enqueue(failure);
					}
				});
	}
}
