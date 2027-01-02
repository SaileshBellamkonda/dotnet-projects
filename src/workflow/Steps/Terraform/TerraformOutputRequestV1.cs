// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The input of <c>Terraform/Output</c>.</summary>
/// <param name="Workspace">The name of a workspace in <see cref="TerraformStepOptions.Workspaces"/>.</param>
public sealed record TerraformOutputRequestV1(string Workspace) : BaseInput;
