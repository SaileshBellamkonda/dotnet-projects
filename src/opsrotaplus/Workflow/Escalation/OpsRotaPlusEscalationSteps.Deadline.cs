// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;
using GoldBull.OpsRotaPlus.Workflow.Internal;
using GoldBull.Workflow;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// The deadline of an acknowledged alert.
internal sealed partial class OpsRotaPlusEscalationSteps
{
	/// <inheritdoc/>
	/// <remarks>
	/// The time comes from the request. A source that throws or takes longer than
	/// <see cref="OpsRotaPlusStepsOptions.DeadlineSourceTimeout"/> is unavailable; its error text is neither logged nor
	/// recorded. A source that stays silent too long is reported to the acknowledger and the fallback group, and a notice
	/// that cannot be sent is tried again at the next evaluation without failing this one.
	/// </remarks>
	public async Task<DeadlineDecisionV1> EvaluateDeadlineAsync(EvaluateDeadlineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false);

		if (alert is null)
		{
			return new DeadlineDecisionV1(DeadlineActionV1.Superseded, null, null);
		}

		bool watched = alert.Status == AlertStatus.Acknowledged;
		DeadlineSourceAnswer answer = watched
			? await AskSourceAsync(alert, cancellationToken).ConfigureAwait(false)
			: new DeadlineSourceAnswer(DeadlineSourceState.NotAsked);
		SlaTarget? target = watched
			? await slaTargets.FindActiveAsync(alert.AssignmentGroupId, alert.Severity, cancellationToken).ConfigureAwait(false)
			: null;
		DeadlineEvaluation evaluation = DeadlineRules.Evaluate(new DeadlineInputs(alert, answer, target, options.Value, request.Now));

		if (evaluation.Deadline != alert.Deadline)
		{
			if (!await alerts.SaveDeadlineAsync(alert.Id, request.RunNumber, evaluation.Deadline, cancellationToken).ConfigureAwait(false))
			{
				// Resolved or replaced since it was read.
				bool current = await CurrentAlertAsync(alert.Id, request.RunNumber, cancellationToken).ConfigureAwait(false) is not null;
				return new DeadlineDecisionV1(current ? DeadlineActionV1.Stop : DeadlineActionV1.Superseded, null, null);
			}

			if (evaluation.Deadline.ResolveBy != alert.Deadline.ResolveBy)
			{
				await AppendAsync(alert.Id, request.RunNumber, AlertEventKind.DeadlineChanged, evaluation.Deadline.Origin?.ToString(), cancellationToken)
					.ConfigureAwait(false);
			}
		}

		if (evaluation.SourceStale)
		{
			await SendNoticeAsync(alert with { Deadline = evaluation.Deadline }, request, context?.StepName, cancellationToken).ConfigureAwait(false);
		}

		return evaluation.Decision;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Without a known active user, or when the acknowledger cannot be reached on any channel, the fallback group is
	/// reminded. The deadline is marked only when every send worked and somebody was reached.
	/// </remarks>
	public async Task<RemindAcknowledgerResultV1> RemindAcknowledgerAsync(RemindAcknowledgerRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false);

		if (alert is null)
		{
			return new RemindAcknowledgerResultV1(0, true);
		}

		if (alert.Status != AlertStatus.Acknowledged || alert.DeadlineWarnedFor == request.Deadline)
		{
			return new RemindAcknowledgerResultV1(0, false);
		}

		NotificationOccurrence occurrence = new()
		{
			RunNumber = request.RunNumber,
			PlanNumber = request.PlanNumber,
			Repeat = 0,
			Level = 0,
			Purpose = AlertNotificationPurpose.Reminder,
			Deadline = request.Deadline,
		};
		PageBatch pages = new(this, alert, context?.StepName);
		await PageAcknowledgerAsync(pages, alert, occurrence, cancellationToken).ConfigureAwait(false);

		if (pages.Notified == 0 && pages.Failures.IsEmpty && options.Value.FallbackGroupId is Guid groupId)
		{
			await PageFallbackGroupAsync(pages, alert.Id, groupId, occurrence, cancellationToken).ConfigureAwait(false);
		}

		if (pages.Failures.TryPeek(out NotificationFailedException? first))
		{
			throw new NotificationFailedException(string.Create(
				CultureInfo.InvariantCulture,
				$"{pages.Failures.Count} of {pages.Tried} deadline reminders failed. First: {first.Message}"));
		}

		if (pages.Notified > 0)
		{
			_ = await alerts.MarkDeadlineWarnedAsync(alert.Id, request.RunNumber, request.Deadline, cancellationToken).ConfigureAwait(false);
		}

		return new RemindAcknowledgerResultV1(pages.Notified, false);
	}

	/// <inheritdoc/>
	public async Task<bool> ReopenForDeadlineAsync(ReopenForDeadlineRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The store checks the run number and the status in the same atomic step.
		return await alerts.ReopenForDeadlineAsync(request.AlertId, request.RunNumber, request.Deadline, cancellationToken).ConfigureAwait(false);
	}

	// The acknowledger, where they are a known active user, on the channels that reached them.
	private async Task PageAcknowledgerAsync(PageBatch pages, Alert alert, NotificationOccurrence occurrence, CancellationToken cancellationToken)
	{
		if (await ActiveAcknowledgerAsync(alert, cancellationToken).ConfigureAwait(false) is not { } userId)
		{
			return;
		}

		IReadOnlyList<NotificationType> channels = await AcknowledgerChannelsAsync(alert, userId, cancellationToken).ConfigureAwait(false);
		await pages.SendAsync(
			channels.Select(channel => new AlertNotificationKey { AlertId = alert.Id, UserId = userId, Channel = channel, Occurrence = occurrence }),
			withoutAddress: null,
			cancellationToken).ConfigureAwait(false);
	}

	private async Task<DeadlineSourceAnswer> AskSourceAsync(Alert alert, CancellationToken cancellationToken)
	{
		if (deadlineSource is null || string.IsNullOrWhiteSpace(alert.TicketReference))
		{
			return new DeadlineSourceAnswer(DeadlineSourceState.NotAsked);
		}

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(options.Value.DeadlineSourceTimeout);

		try
		{
			// The wait ends on time also for a source that ignores the token.
			AlertTicketDeadline? ticket = await deadlineSource.GetAsync(alert.TicketReference, limit.Token).WaitAsync(limit.Token).ConfigureAwait(false);
			return ticket is null
				? new DeadlineSourceAnswer(DeadlineSourceState.NoSuchTicket)
				: new DeadlineSourceAnswer(DeadlineSourceState.Found, ticket);
		}
#pragma warning disable CA1031 // Whatever a host source throws means unavailable.
		catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
		{
			LogSourceUnavailable(alert.Id, deadlineSource.GetType().Name, failure.GetType().Name);
			return new DeadlineSourceAnswer(DeadlineSourceState.Unavailable);
		}
	}

	// Tells the acknowledger and the fallback group that the deadline cannot be read. The claim of each send makes it
	// once for the plan of a run.
	private async Task SendNoticeAsync(Alert alert, EvaluateDeadlineRequestV1 request, string? stepName, CancellationToken cancellationToken)
	{
		NotificationOccurrence occurrence = new()
		{
			RunNumber = request.RunNumber,
			PlanNumber = request.PlanNumber,
			Repeat = 0,
			Level = 0,
			Purpose = AlertNotificationPurpose.Notice,
		};
		PageBatch pages = new(this, alert, stepName);
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(options.Value.SendTimeout);

		try
		{
			await PageAcknowledgerAsync(pages, alert, occurrence, limit.Token).ConfigureAwait(false);

			if (options.Value.FallbackGroupId is Guid groupId)
			{
				await PageFallbackGroupAsync(pages, alert.Id, groupId, occurrence, limit.Token).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			LogNoticeTimedOut(alert.Id);
		}

		// Once, with the first notice that goes out; later evaluations find it sent.
		if (pages.FirstSent)
		{
			await AppendAsync(alert.Id, request.RunNumber, AlertEventKind.DeadlineSourceUnavailable, null, cancellationToken).ConfigureAwait(false);
		}

		if (pages.Failures.TryPeek(out NotificationFailedException? first))
		{
			LogNoticeFailed(first, alert.Id, pages.Failures.Count);
		}
	}

	private async Task<Guid?> ActiveAcknowledgerAsync(Alert alert, CancellationToken cancellationToken)
		=> alert.AcknowledgedBy?.UserId is { } userId
			&& await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false) is { IsActive: true }
				? userId
				: null;

	// The channels that reached the person for this alert, else those of the first level of the group.
	private async Task<IReadOnlyList<NotificationType>> AcknowledgerChannelsAsync(Alert alert, Guid userId, CancellationToken cancellationToken)
	{
		IReadOnlyList<NotificationType> reached = await alerts.GetNotifiedChannelsAsync(alert.Id, userId, cancellationToken).ConfigureAwait(false);

		if (reached.Count > 0)
		{
			return reached;
		}

		IReadOnlyList<EscalationMatrix> matrices = await data.GetEscalationMatricesByAssignmentGroupIdAsync(alert.AssignmentGroupId, cancellationToken).ConfigureAwait(false);
		EscalationMatrix[] active = [.. matrices.Where(matrix => matrix.IsActive && matrix.NotificationType is not null)];
		return active.Length == 0
			? []
			: [.. active.Where(matrix => matrix.Level == active.Min(entry => entry.Level)).Select(matrix => matrix.NotificationType!.Value).Distinct()];
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The deadline source {Source} did not answer for alert {AlertId}: {Failure}.")]
	private partial void LogSourceUnavailable(Guid alertId, string source, string failure);

	[LoggerMessage(Level = LogLevel.Warning, Message = "The deadline notice of alert {AlertId} took too long and is tried again later.")]
	private partial void LogNoticeTimedOut(Guid alertId);

	[LoggerMessage(Level = LogLevel.Warning, Message = "{Failures} deadline notices of alert {AlertId} failed and are tried again later.")]
	private partial void LogNoticeFailed(Exception failure, Guid alertId, int failures);
}
