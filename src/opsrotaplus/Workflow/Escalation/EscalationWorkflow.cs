// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Escalates one alert: pages level by level until someone acknowledges or resolves it, and pages the fallback group when
/// nobody does.
/// </summary>
/// <remarks>
/// The stored alert is the truth. The event of the alert only shortens a wait, and every step that pages reads the alert
/// again, so a lost event neither keeps nor loses a page.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = EscalationNames.WORKFLOW, Version = EscalationNames.VERSION, Label = "Escalate an alert",
	Description = "Pages the people on call level by level until someone acknowledges or resolves an alert.", ConnectionsMarked = true)]
internal sealed class EscalationWorkflow(IOptions<OpsRotaPlusStepsOptions> options, ILogger<EscalationWorkflow> logger)
	: WorkflowBase<EscalationInputV1, EscalationResultV1>
{
	/// <inheritdoc/>
	protected override Task<EscalationResultV1> ExecuteAsync(WorkflowRunContext context, EscalationInputV1 input)
		// The only option read here. A time limit is not part of what history records, so changing it does not break a replay;
		// what shapes the history comes in the input.
		=> new EscalationRun(context, input, options.Value.SendTimeout, context.CreateReplaySafeLogger(logger)).RunAsync();
}
