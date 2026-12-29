// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// The automation workflows, which run beside the levels: no page waits for them.
internal sealed partial class EscalationRun
{
	private async Task RunAutomationsAsync()
	{
		IReadOnlyList<AutomationMatchV1> matches = await _steps
			.MatchAutomationRulesAsync(new MatchAutomationRulesRequestV1(_input.AlertId, _input.RunNumber))
			.ConfigureAwait(true);
		await Task.WhenAll(matches.Select(RunAutomationAsync)).ConfigureAwait(true);
	}

	// A failed automation is recorded and changes nothing about the escalation.
	private async Task RunAutomationAsync(AutomationMatchV1 match)
	{
		string detail = string.Create(CultureInfo.InvariantCulture, $"Automation rule {match.RuleId}");

		// Visible in instance lists, because it is work of its own that an operator may look for.
		Task<JsonElement?> workflow = _context.CreateSubWorkflow<JsonElement?>(
			match.WorkflowName,
			match.WorkflowVersion,
			EscalationNames.AutomationInstanceId(_input.AlertId, match.RuleId),
			(object?)match.Input ?? new JsonObject(),
			new SubWorkflowOptions { IsHidden = false });
		await RecordAsync(AlertEventKind.AutomationStarted, detail).ConfigureAwait(true);

		try
		{
			_ = await workflow.ConfigureAwait(true);
		}
		catch (SubWorkflowFailedException failure)
		{
			LogAutomationFailed(failure, _input.AlertId, match.RuleId);
			await RecordAsync(AlertEventKind.AutomationFailed, detail).ConfigureAwait(true);
		}
	}

	[LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "The workflow of automation rule {RuleId} for alert {AlertId} failed.")]
	private partial void LogAutomationFailed(Exception failure, Guid alertId, Guid ruleId);
}
