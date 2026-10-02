// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowWorker;

/// <summary>The purchase <see cref="PurchaseApprovalWorkflow"/> asks about.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches a workflow declaring this as its input type.")]
internal sealed record PurchaseRequest : BaseInput
{
	/// <summary>Gets what an approver is asked to decide, as it is shown to them.</summary>
	public required string Description { get; init; }
}

/// <summary>What was decided about a purchase.</summary>
internal sealed record PurchaseDecision : BaseResult
{
	/// <summary>Gets what was decided, which is <see cref="ApprovalDecision.TimeOut"/> when nobody did in time.</summary>
	public required ApprovalDecision Decision { get; init; }

	/// <summary>Gets why, or <see langword="null"/> when no reason was given.</summary>
	public string? Reason { get; init; }
}

/// <summary>
/// The approval demonstration of this sample: asks one group to approve a purchase and completes with what it decided.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(PurchaseApprovalWorkflow), Version = "V1")]
internal sealed class PurchaseApprovalWorkflow : WorkflowBase<PurchaseRequest, PurchaseDecision>
{
	// The group the sample API's approval demo puts every caller in.
	private const string APPROVER_GROUP = "demo-approvers";

	/// <inheritdoc/>
	protected override async Task<PurchaseDecision> ExecuteAsync(WorkflowRunContext context, PurchaseRequest input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		ApprovalResult result = await context.RequestApproval(APPROVER_GROUP, input.Description, TimeSpan.FromDays(7)).ConfigureAwait(true);

		return new PurchaseDecision { Decision = result.Decision, Reason = result.Reason };
	}
}
