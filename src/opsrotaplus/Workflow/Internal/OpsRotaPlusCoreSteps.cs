// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Implements <see cref="IOpsRotaPlusCoreSteps"/> over the data operations and the alert store.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed partial class OpsRotaPlusCoreSteps(
	IOpsRotaPlusDataOperations data,
	IOpsRotaPlusAlertStore alerts,
	ILogger<OpsRotaPlusCoreSteps> logger) : IOpsRotaPlusCoreSteps
{
	private readonly ILogger<OpsRotaPlusCoreSteps> _logger = logger;

	/// <inheritdoc/>
	/// <remarks>
	/// Rules of equal order are taken by identifier and only the first is returned: a next call that passes that order
	/// skips the others. A rule whose condition cannot be evaluated does not match and is logged.
	/// </remarks>
	public async Task<Guid?> GetApplicableAutomationRuleAsync(MaskedJson ticketData, int? lastProcessedRuleOrder = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(ticketData);

		IReadOnlyList<AutomationRule> rules = await data.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(false);
		JsonNode ticket = ticketData.Value;

		foreach (AutomationRule rule in rules
			.Where(rule => rule.IsActive && (lastProcessedRuleOrder is null || rule.Order > lastProcessedRuleOrder))
			.OrderBy(rule => rule.Order)
			.ThenBy(rule => rule.Id))
		{
			switch (EscalationConditions.Evaluate(rule.Conditions, ticket))
			{
				case EscalationConditionResult.Matched:
					return rule.Id;
				case EscalationConditionResult.Invalid:
					LogInvalidRuleCondition(rule.Id);
					break;
			}
		}

		return null;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The person has to be on shift at <paramref name="startTime"/>; <paramref name="endTime"/> is not used. Each call
	/// moves the turn of the group on, so a repeated call can answer another person.
	/// </remarks>
	public Task<Guid?> GetNextAvailableResourceAsync(Guid assignmentGroupId, DateTimeOffset startTime, DateTimeOffset endTime, IEnumerable<Guid>? excludeResourceIds = null, CancellationToken cancellationToken = default)
		=> alerts.GetNextOnCallAsync(
			assignmentGroupId,
			startTime.UtcDateTime,
			excludeResourceIds is null ? null : [.. excludeResourceIds],
			cancellationToken);

	/// <inheritdoc/>
	/// <remarks>
	/// A level whose condition cannot be evaluated matches, so that somebody is still notified, and is logged.
	/// </remarks>
	public async Task<Guid?> GetApplicableEscalationMatrixIdAsync(Guid assignmentGroupId, MaskedJson ticketData, int? lastProcessedLevel = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(ticketData);

		IReadOnlyList<EscalationMatrix> levels = await data.GetEscalationMatricesByAssignmentGroupIdAsync(assignmentGroupId, cancellationToken).ConfigureAwait(false);
		JsonNode ticket = ticketData.Value;

		foreach (EscalationMatrix level in levels
			.Where(level => level.IsActive && (lastProcessedLevel is null || level.Level > lastProcessedLevel))
			.OrderBy(level => level.Level)
			.ThenBy(level => level.Id))
		{
			switch (EscalationConditions.Evaluate(level.Conditions, ticket))
			{
				case EscalationConditionResult.Matched:
					return level.Id;
				case EscalationConditionResult.Invalid:
					LogInvalidLevelCondition(level.Id);
					return level.Id;
			}
		}

		return null;
	}

	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The condition of automation rule {RuleId} cannot be evaluated; the rule does not apply.")]
	private partial void LogInvalidRuleCondition(Guid ruleId);

	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The condition of escalation level {LevelId} cannot be evaluated; the level applies.")]
	private partial void LogInvalidLevelCondition(Guid levelId);
}
