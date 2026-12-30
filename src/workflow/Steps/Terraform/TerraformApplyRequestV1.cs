// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The input of <c>Terraform/Apply</c>.</summary>
/// <param name="Workspace">The workspace that was planned.</param>
/// <param name="PlanId">The identifier that <c>Terraform/Plan</c> returned.</param>
/// <param name="PlanSha256">The hash that was approved, as <c>Terraform/Plan</c> returned it.</param>
public sealed record TerraformApplyRequestV1(string Workspace, string PlanId, string PlanSha256) : BaseInput;
