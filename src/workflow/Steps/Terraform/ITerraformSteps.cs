// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>Defines the steps that plan, apply and read a configured Terraform or OpenTofu workspace.</summary>
/// <remarks>
/// <para>
/// A request names a workspace of <see cref="TerraformStepOptions.Workspaces"/>. The configuration directory, its providers and its provisioners are
/// trusted code of the worker. The state is kept by the backend of the configuration; these steps do not handle state files.
/// </para>
/// <para>
/// <c>Terraform/Plan</c> saves a plan file and returns its identifier and SHA-256. <c>Terraform/Apply</c> applies only that file, and only when the
/// passed hash is the hash of the file. A workflow asks for approval between the two. A step cannot prove that an approval happened.
/// </para>
/// <para>Apply is not safe to repeat: a workflow schedules it with one attempt.</para>
/// </remarks>
public interface ITerraformSteps
{
	/// <summary>Plans a workspace and saves the plan.</summary>
	/// <param name="request">The workspace, its variables and whether to plan a removal of everything.</param>
	/// <param name="context">The running step, which the engine supplies. A saved plan belongs to its workflow instance.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the program.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the changes and the identifier and hash of the saved plan.</returns>
	/// <exception cref="StepFailureException">
	/// The workspace or a variable is refused (before any process starts), the program cannot be started, takes too long or fails, or the plan cannot
	/// be read. No message holds a secret or text of the program.
	/// </exception>
	[Step(Name = "Terraform/Plan", Version = "V1", Label = "Plan a Terraform workspace",
		Description = "Plans a configured workspace and saves the plan for a later apply.", ConnectionsMarked = true)]
	Task<TerraformPlanResultV1> PlanV1Async(TerraformPlanRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Applies a saved plan, if its hash is the passed one.</summary>
	/// <param name="request">The workspace, the plan and the hash that was approved.</param>
	/// <param name="context">The running step, which the engine supplies. A saved plan belongs to its workflow instance.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that asks the program to stop and ends it after the grace period.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the program wrote.</returns>
	/// <exception cref="StepFailureException">
	/// Applying is off, the plan is missing, expired or has another hash, it removes a resource while <see cref="TerraformStepOptions.AllowDestroy"/>
	/// is off, or the program cannot be started, takes too long or fails.
	/// </exception>
	[Step(Name = "Terraform/Apply", Version = "V1", Label = "Apply a Terraform plan",
		Description = "Applies exactly the saved plan whose hash is passed in.", ConnectionsMarked = true)]
	Task<TerraformApplyResultV1> ApplyV1Async(TerraformApplyRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the outputs of a workspace that are not sensitive.</summary>
	/// <param name="request">The workspace.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that stops the program.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the outputs.</returns>
	/// <exception cref="StepFailureException">The workspace is refused, or the program cannot be started, takes too long or fails.</exception>
	[Step(Name = "Terraform/Output", Version = "V1", Label = "Read Terraform outputs",
		Description = "Reads the outputs of a workspace that are not marked sensitive.", ConnectionsMarked = true)]
	Task<TerraformOutputResultV1> OutputV1Async(TerraformOutputRequestV1 request, CancellationToken cancellationToken = default);
}
