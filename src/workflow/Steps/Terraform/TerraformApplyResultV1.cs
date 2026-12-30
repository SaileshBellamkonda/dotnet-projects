// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The result of <c>Terraform/Apply</c>.</summary>
/// <param name="Output">The end of what the program wrote, with the secrets the step knows replaced.</param>
/// <param name="Truncated">Whether the start of the text was cut at <see cref="TerraformStepOptions.MaxOutputLength"/>.</param>
public sealed record TerraformApplyResultV1(string Output, bool Truncated) : BaseResult;
