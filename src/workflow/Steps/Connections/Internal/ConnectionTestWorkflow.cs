// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections.Internal;

/// <summary>Tests one connection, so that it can be tried by whoever may start a workflow.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow dispatcher creates it.")]
[Workflow(Name = "Connections/TestWorkflow", Version = "V1", Label = "Test a connection",
	Description = "Checks that a named connection reaches its service and is accepted by it.", ConnectionsMarked = true)]
internal sealed class ConnectionTestWorkflow : WorkflowBase<ConnectionTestWorkflowInput, ConnectionTestWorkflowResult>
{
	/// <inheritdoc />
	protected override async Task<ConnectionTestWorkflowResult> ExecuteAsync(WorkflowRunContext context, ConnectionTestWorkflowInput input)
	{
		IConnectionSteps steps = context.CreateClient<IConnectionSteps>();
		ConnectionTestResult result = await steps.TestV1Async(input.ConnectionName).ConfigureAwait(true);
		return new ConnectionTestWorkflowResult { Test = result };
	}
}
