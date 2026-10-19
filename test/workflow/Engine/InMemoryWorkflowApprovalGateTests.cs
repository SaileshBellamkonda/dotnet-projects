// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Holds <see cref="InMemoryWorkflowApprovalGate"/> to the gate conformance suite.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit discovers only public test classes; every test of this class is inherited from its base.")]
public sealed class InMemoryWorkflowApprovalGateTests : WorkflowApprovalGateConformanceTests
{
	/// <inheritdoc/>
	protected override Task<IWorkflowApprovalGate> CreateGateAsync(CancellationToken cancellationToken)
		=> Task.FromResult<IWorkflowApprovalGate>(new InMemoryWorkflowApprovalGate());

	/// <inheritdoc/>
	protected override Task<int> CountOpenAsync(IWorkflowApprovalGate gate, string approvalId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(gate);

		return Task.FromResult(((InMemoryWorkflowApprovalGate)gate).OpenApprovals.Count(approval => string.Equals(approval.ApprovalId, approvalId, StringComparison.Ordinal)));
	}
}
