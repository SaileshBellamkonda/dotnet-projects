// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The result of <c>Terraform/Output</c>.</summary>
/// <param name="Outputs">The outputs that are not marked sensitive, by name.</param>
/// <param name="Truncated">Whether outputs were left out because together they pass <see cref="TerraformStepOptions.MaxOutputLength"/>.</param>
/// <remarks>The workflow history keeps the values. An output that holds a secret has to be marked sensitive in the configuration.</remarks>
public sealed record TerraformOutputResultV1(IReadOnlyDictionary<string, JsonElement> Outputs, bool Truncated) : BaseResult;
