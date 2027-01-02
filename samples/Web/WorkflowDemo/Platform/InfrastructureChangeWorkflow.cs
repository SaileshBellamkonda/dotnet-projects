// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Steps.Terraform;

namespace GoldBull.Web.WorkflowDemo.Platform;

/// <summary>An infrastructure change somebody asks for.</summary>
internal sealed record InfrastructureChangeInput : BaseInput
{
	/// <summary>Gets the name the configuration puts into its resource.</summary>
	public string Name { get; init; } = "demo";

	/// <summary>Gets how long the approval stays open.</summary>
	public int ApprovalTimeoutSeconds { get; init; } = 86_400;
}

/// <summary>How an infrastructure change ended.</summary>
internal enum InfrastructureChangeOutcome
{
	/// <summary>The approved plan was applied.</summary>
	Applied,

	/// <summary>The plan had nothing to change.</summary>
	NoChanges,

	/// <summary>The approver said no, or nobody decided in time.</summary>
	NotApproved,
}

/// <summary>What became of an infrastructure change.</summary>
internal sealed record InfrastructureChangeDecision : BaseResult
{
	/// <summary>Gets how it ended.</summary>
	public required InfrastructureChangeOutcome Outcome { get; init; }

	/// <summary>Gets the hash of the plan that was shown to the approver.</summary>
	public required string PlanSha256 { get; init; }
}

/// <summary>
/// Plan, approve, apply: the approver sees what the plan changes and its hash, and the apply step is given that hash, so that it runs no other plan.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class InfrastructureChangeWorkflow : WorkflowBase<InfrastructureChangeInput, InfrastructureChangeDecision>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "InfrastructureChange";

	private string _stage = "planning";

	/// <inheritdoc/>
	protected override async Task<InfrastructureChangeDecision> ExecuteAsync(WorkflowRunContext context, InfrastructureChangeInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		ITerraformSteps terraform = context.CreateClient<ITerraformSteps>();
		TerraformPlanResultV1 plan = await terraform
			.PlanV1Async(new TerraformPlanRequestV1(DemoTerraform.WORKSPACE, new Dictionary<string, JsonElement> { ["name"] = JsonSerializer.SerializeToElement(input.Name) }))
			.ConfigureAwait(true);
		if (!plan.HasChanges)
		{
			_stage = "nothing to change";
			return new InfrastructureChangeDecision { Outcome = InfrastructureChangeOutcome.NoChanges, PlanSha256 = plan.PlanSha256 };
		}

		_stage = "waiting for approval";
		ApprovalResult approval = await context.RequestApproval(
			DemoApprovalAuthorizer.INFRASTRUCTURE_GROUP,
			FormattableString.Invariant($"Apply the plan with SHA-256 {plan.PlanSha256}: {plan.Add} to add, {plan.Change} to change, {plan.Destroy} to destroy"),
			TimeSpan.FromSeconds(input.ApprovalTimeoutSeconds)).ConfigureAwait(true);
		if (approval.Decision != ApprovalDecision.Approve)
		{
			_stage = "not approved";
			return new InfrastructureChangeDecision { Outcome = InfrastructureChangeOutcome.NotApproved, PlanSha256 = plan.PlanSha256 };
		}

		// One attempt: an apply that failed halfway must not run again on its own
		_stage = "applying";
		_ = await terraform.ApplyV1Async(new TerraformApplyRequestV1(DemoTerraform.WORKSPACE, plan.PlanId, plan.PlanSha256)).ConfigureAwait(true);
		_stage = "applied";
		return new InfrastructureChangeDecision { Outcome = InfrastructureChangeOutcome.Applied, PlanSha256 = plan.PlanSha256 };
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => _stage;
}
