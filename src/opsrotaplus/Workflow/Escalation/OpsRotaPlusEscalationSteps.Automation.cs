// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Internal;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// Which automation rules a run has to start.
internal sealed partial class OpsRotaPlusEscalationSteps
{
	/// <inheritdoc/>
	/// <remarks>
	/// Every matching rule is claimed for the run, so that no later run of the alert starts it again. A rule that cannot be
	/// started, because its workflow is not allowed or it is an Ansible rule, is recorded and left out. A rule whose
	/// condition cannot be evaluated does not match and is recorded.
	/// </remarks>
	public async Task<IReadOnlyList<AutomationMatchV1>> MatchAutomationRulesAsync(MatchAutomationRulesRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		Alert? alert = await alerts.GetAsync(request.AlertId, cancellationToken).ConfigureAwait(false);

		if (alert is null)
		{
			return [];
		}

		Dictionary<Guid, AutomationRule> matched = [];

		foreach (AutomationRule rule in (await data.GetActiveAutomationRulesAsync(cancellationToken).ConfigureAwait(false))
			.Where(rule => rule.IsActive)
			.OrderBy(rule => rule.Order)
			.ThenBy(rule => rule.Id))
		{
			EscalationConditionResult condition = EscalationConditions.Evaluate(rule.Conditions, alert.Data);

			if (condition == EscalationConditionResult.Matched)
			{
				matched.Add(rule.Id, rule);
			}
			else if (condition == EscalationConditionResult.Invalid)
			{
				LogInvalidRuleCondition(rule.Id);

				if (alert.RunNumber == request.RunNumber)
				{
					await AppendForRuleAsync(request, rule.Id, AlertEventKind.ConditionInvalid, cancellationToken).ConfigureAwait(false);
				}
			}
		}

		if (matched.Count == 0)
		{
			return [];
		}

		// The claim is for the current run only, and answers a retry of this run what it answered before.
		IReadOnlyList<Guid> claimed = await alerts
			.ClaimAutomationRulesAsync(request.AlertId, request.RunNumber, [.. matched.Keys], cancellationToken)
			.ConfigureAwait(false);
		List<AutomationMatchV1> matches = [];

		foreach (Guid ruleId in claimed)
		{
			(AutomationMatchV1? match, AlertEventKind refusal) = Startable(matched[ruleId]);

			if (match is null)
			{
				await AppendForRuleAsync(request, ruleId, refusal, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				matches.Add(match);
			}
		}

		return matches;
	}

	private static string? Text(JsonNode config, string key)
		=> config is JsonObject values && values[key] is JsonValue value && value.GetValueKind() == JsonValueKind.String
			? value.GetValue<string>()
			: null;

	// Either the workflow to start, or why the rule cannot start one.
	private (AutomationMatchV1? Match, AlertEventKind Refusal) Startable(AutomationRule rule)
	{
		if (rule.Tool != AutomationTool.Workflow)
		{
			return (null, AlertEventKind.AutomationUnsupported);
		}

		string? name = Text(rule.ToolConfig, "workflow_name");

		if (name is null || !options.Value.AllowedAutomationWorkflows.Contains(name, StringComparer.Ordinal))
		{
			return (null, AlertEventKind.AutomationNotAllowed);
		}

		string? version = Text(rule.ToolConfig, "workflow_version");

		// A version of another JSON type must not quietly become the default version.
		if (version is null && rule.ToolConfig["workflow_version"] is not null)
		{
			return (null, AlertEventKind.AutomationFailed);
		}

		try
		{
			// Masked here, before the output of this step is recorded.
			MaskedJson? input = rule.ToolConfig["workflow_input"];
			return (new AutomationMatchV1(rule.Id, name, version, input), default);
		}
		catch (ArgumentException exception)
		{
			LogInputRefused(exception, rule.Id);
			return (null, AlertEventKind.AutomationFailed);
		}
	}

	private Task AppendForRuleAsync(MatchAutomationRulesRequestV1 request, Guid ruleId, AlertEventKind kind, CancellationToken cancellationToken)
		=> AppendAsync(request.AlertId, request.RunNumber, kind, string.Create(CultureInfo.InvariantCulture, $"Automation rule {ruleId}"), cancellationToken);

	[LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The condition of automation rule {RuleId} cannot be evaluated; the rule does not apply.")]
	private partial void LogInvalidRuleCondition(Guid ruleId);

	[LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "The configured input of automation rule {RuleId} is refused; its workflow is not started.")]
	private partial void LogInputRefused(Exception exception, Guid ruleId);
}
