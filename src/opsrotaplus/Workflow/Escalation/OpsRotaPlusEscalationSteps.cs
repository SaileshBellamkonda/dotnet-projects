// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using GoldBull.OpsRotaPlus.Workflow.Internal;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Implements <see cref="IOpsRotaPlusEscalationSteps"/> over the data operations and the alert store.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed partial class OpsRotaPlusEscalationSteps(
	IOpsRotaPlusDataOperations data,
	IOpsRotaPlusAlertStore alerts,
	IOpsRotaPlusSlaStore slaTargets,
	IOpsRotaPlusMessageComposer composer,
	EscalationSender sender,
	IOptions<OpsRotaPlusStepsOptions> options,
	ILogger<OpsRotaPlusEscalationSteps> logger,
	IOpsRotaPlusAlertDeadlineSource? deadlineSource = null) : IOpsRotaPlusEscalationSteps
{
	private readonly ILogger<OpsRotaPlusEscalationSteps> _logger = logger;

	/// <inheritdoc/>
	public async Task<AlertStateV1> OpenAlertAsync(OpenAlertRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await alerts.GetAsync(request.AlertId, cancellationToken).ConfigureAwait(false);
		return State(alert, request.RunNumber);
	}

	/// <inheritdoc/>
	public async Task<Guid?> AssignOnCallAsync(AssignOnCallRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The store checks the run number in the same atomic step as the assignment.
		return await alerts.AssignOnCallAsync(request.AlertId, request.AssignmentGroupId, request.RunNumber, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Levels are ordered by level number and then by id. A level whose condition cannot be evaluated applies, so that
	/// somebody is still notified, and is recorded. A superseded run gets no level.
	/// </remarks>
	public async Task<IReadOnlyList<EscalationLevelV1>> PlanLevelsAsync(PlanLevelsRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false);

		if (alert is null)
		{
			return [];
		}

		IReadOnlyList<EscalationMatrix> matrices = await data.GetEscalationMatricesByAssignmentGroupIdAsync(request.AssignmentGroupId, cancellationToken).ConfigureAwait(false);
		List<EscalationLevelV1> levels = [];

		foreach (EscalationMatrix matrix in matrices.Where(matrix => matrix.IsActive).OrderBy(matrix => matrix.Level).ThenBy(matrix => matrix.Id))
		{
			EscalationConditionResult condition = EscalationConditions.Evaluate(matrix.Conditions, alert.Data);

			if (condition == EscalationConditionResult.NotMatched)
			{
				continue;
			}

			if (condition == EscalationConditionResult.Invalid)
			{
				LogInvalidLevelCondition(matrix.Id);
				await AppendAsync(
					request.AlertId,
					request.RunNumber,
					AlertEventKind.ConditionInvalid,
					string.Create(CultureInfo.InvariantCulture, $"Escalation level {matrix.Id}"),
					cancellationToken).ConfigureAwait(false);
			}

			levels.Add(new EscalationLevelV1(
				matrix.Id,
				matrix.Level,
				matrix.DelaySeconds,
				matrix.Action,
				matrix.TargetUserId,
				matrix.TargetGroupId,
				matrix.TargetOnCall,
				matrix.NotificationType));
		}

		return levels;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The target is read from the matrix entry as it is now; an entry that no longer exists, or that hands the alert over,
	/// notifies nobody. An on-call entry assigns the person on call of its group first.
	/// </remarks>
	public async Task<ResolveRecipientsResultV1> ResolveRecipientsAsync(ResolveRecipientsRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false) is null)
		{
			return new ResolveRecipientsResultV1([], Superseded: true);
		}

		EscalationMatrix? matrix = await data.GetEscalationMatrixByIdAsync(request.MatrixId, cancellationToken).ConfigureAwait(false);

		if (matrix is null || matrix.Action != EscalationAction.Notify)
		{
			return new ResolveRecipientsResultV1([], Superseded: false);
		}

		return new ResolveRecipientsResultV1(await RecipientsAsync(request, matrix, cancellationToken).ConfigureAwait(false), Superseded: false);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The store marks the alert in one conditional write, so an acknowledgement that lands at the same time is kept.
	/// </remarks>
	public async Task<AlertStateV1> CloseEscalationAsync(CloseEscalationRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await alerts.MarkUnacknowledgedAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false);
		return State(alert, request.RunNumber);
	}

	/// <inheritdoc/>
	public async Task<bool> RecordAlertEventAsync(RecordAlertEventRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (await CurrentAlertAsync(request.AlertId, request.RunNumber, cancellationToken).ConfigureAwait(false) is null)
		{
			return false;
		}

		await AppendAsync(request.AlertId, request.RunNumber, request.Kind, request.Detail, cancellationToken).ConfigureAwait(false);
		return true;
	}

	// An alert that no longer exists is answered like a newer run: there is nothing left for this run to do.
	private static AlertStateV1 State(Alert? alert, int runNumber)
		=> alert is null
			? new AlertStateV1(AlertStatus.Resolved, Guid.Empty, null, Superseded: true)
			: new AlertStateV1(alert.Status, alert.AssignmentGroupId, alert.AssigneeUserId, alert.RunNumber != runNumber);

	private async Task<Alert?> CurrentAlertAsync(Guid alertId, int runNumber, CancellationToken cancellationToken)
	{
		Alert? alert = await alerts.GetAsync(alertId, cancellationToken).ConfigureAwait(false);
		return alert?.RunNumber == runNumber ? alert : null;
	}

	private Task AppendAsync(Guid alertId, int runNumber, AlertEventKind kind, string? detail, CancellationToken cancellationToken)
		=> alerts.AppendEventAsync(new AlertEvent { AlertId = alertId, RunNumber = runNumber, Kind = kind, Detail = detail }, cancellationToken);

	private async Task<IReadOnlyList<Guid>> RecipientsAsync(ResolveRecipientsRequestV1 request, EscalationMatrix matrix, CancellationToken cancellationToken)
	{
		if (matrix.TargetOnCall)
		{
			Guid? onCall = await alerts.AssignOnCallAsync(request.AlertId, matrix.AssignmentGroupId, request.RunNumber, cancellationToken).ConfigureAwait(false);
			return onCall is Guid assigned ? [assigned] : [];
		}

		if (matrix.TargetUserId is Guid userId)
		{
			User? user = await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false);
			return user is { IsActive: true } ? [userId] : [];
		}

		if (matrix.TargetGroupId is not Guid groupId)
		{
			return [];
		}

		IReadOnlyList<User> members = await data.GetActiveUsersInGroupAsync(groupId, cancellationToken).ConfigureAwait(false);
		Guid[] active = [.. members.Where(member => member.IsActive).Select(member => member.Id).Order()];
		int cap = options.Value.MaxRecipientsPerLevel;

		if (active.Length <= cap)
		{
			return active;
		}

		LogRecipientsCapped(matrix.Id, active.Length, cap);
		return active[..cap];
	}

	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The condition of escalation level {LevelId} cannot be evaluated; the level applies.")]
	private partial void LogInvalidLevelCondition(Guid levelId);

	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Escalation level {LevelId} names {Count} active users; only {Cap} are notified.")]
	private partial void LogRecipientsCapped(Guid levelId, int count, int cap);
}
