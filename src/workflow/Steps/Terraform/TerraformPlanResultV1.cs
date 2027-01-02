// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The result of <c>Terraform/Plan</c>.</summary>
/// <param name="HasChanges">Whether applying the plan would change anything.</param>
/// <param name="Add">How many resources would be created, replacements included.</param>
/// <param name="Change">How many resources would be changed in place.</param>
/// <param name="Destroy">How many resources would be removed, replacements included.</param>
/// <param name="Resources">The resources that change, as address and action, without any value.</param>
/// <param name="PlanId">The identifier of the saved plan.</param>
/// <param name="PlanSha256">The SHA-256 of the saved plan in hexadecimal, which <c>Terraform/Apply</c> asks for.</param>
/// <param name="Truncated">Whether <paramref name="Resources"/> was cut at <see cref="TerraformStepOptions.MaxOutputLength"/>; the counts are not.</param>
public sealed record TerraformPlanResultV1(
	bool HasChanges,
	int Add,
	int Change,
	int Destroy,
	IReadOnlyList<TerraformResourceChangeV1> Resources,
	string PlanId,
	string PlanSha256,
	bool Truncated) : BaseResult;
