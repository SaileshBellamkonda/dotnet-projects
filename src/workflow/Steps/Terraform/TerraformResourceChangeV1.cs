// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>One resource that a plan changes.</summary>
/// <param name="Address">The address of the resource.</param>
/// <param name="Action">
/// The actions of the plan joined by a comma, such as <c>create</c>, <c>update</c>, <c>delete</c>, <c>delete,create</c> for a replacement or
/// <c>forget</c>.
/// </param>
public sealed record TerraformResourceChangeV1(string Address, string Action);
