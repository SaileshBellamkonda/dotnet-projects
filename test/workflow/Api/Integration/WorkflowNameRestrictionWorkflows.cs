// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>Asks for an approval of the operations group and then completes; its name starts with <c>Orders</c>.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "OrdersApprove", Version = "V1")]
internal sealed class OrdersApproveWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.RequestApproval("operations", "Ship the order.", TimeSpan.FromMinutes(10)).ConfigureAwait(true);
		return new();
	}
}

/// <summary>Asks for an approval of the operations group and then completes; its name starts with <c>Payroll</c>.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "PayrollApprove", Version = "V1")]
internal sealed class PayrollApproveWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.RequestApproval("operations", "Pay the staff.", TimeSpan.FromMinutes(10)).ConfigureAwait(true);
		return new();
	}
}

/// <summary>A workflow of the <c>Orders</c> family that starts a child of the <c>Payroll</c> family and waits for it.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "OrdersParent", Version = "V1")]
internal sealed class OrdersParentWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.CreateSubWorkflow<EmptyResult>("PayrollChild", "V1", null, new EmptyInput(), new SubWorkflowOptions { IsHidden = false }).ConfigureAwait(true);
		return new();
	}
}

/// <summary>The child of <see cref="OrdersParentWorkflow"/>, of the <c>Payroll</c> family; it completes at once.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = "PayrollChild", Version = "V1")]
internal sealed class PayrollChildWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
		=> Task.FromResult(new EmptyResult());
}
