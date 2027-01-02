// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The input of <c>Terraform/Plan</c>.</summary>
/// <param name="Workspace">The name of a workspace in <see cref="TerraformStepOptions.Workspaces"/>. It is not a path.</param>
/// <param name="Variables">
/// Values of input variables, or <see langword="null"/> for none. The workflow history keeps them, so they must hold no secret. A variable that the
/// options mark as secret cannot be passed.
/// </param>
/// <param name="Destroy">Whether to plan the removal of everything, which <see cref="TerraformStepOptions.AllowDestroy"/> has to allow.</param>
public sealed record TerraformPlanRequestV1(
	string Workspace,
	IReadOnlyDictionary<string, JsonElement>? Variables = null,
	bool Destroy = false) : BaseInput;
