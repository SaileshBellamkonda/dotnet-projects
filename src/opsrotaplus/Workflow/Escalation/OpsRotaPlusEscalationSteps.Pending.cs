// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

// The steps that are still missing. The class is not registered with a worker while any is left.
internal sealed partial class OpsRotaPlusEscalationSteps
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<AutomationMatchV1>> MatchAutomationRulesAsync(MatchAutomationRulesRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeadlineDecisionV1> EvaluateDeadlineAsync(EvaluateDeadlineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RemindAcknowledgerResultV1> RemindAcknowledgerAsync(RemindAcknowledgerRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<bool> ReopenForDeadlineAsync(ReopenForDeadlineRequestV1 request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
