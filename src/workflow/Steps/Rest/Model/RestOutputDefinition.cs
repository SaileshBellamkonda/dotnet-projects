// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>What an operation returns from a response.</summary>
public sealed record RestOutputDefinition
{
	/// <summary>Gets the JMESPath expression over <c>{status, headers, body}</c>.</summary>
	/// <value>An expression, or <see langword="null"/> to return the body.</value>
	public string? Select { get; init; }

	/// <summary>Gets the JSON Schema of the result.</summary>
	/// <value>A schema of the supported subset, or <see langword="null"/>.</value>
	public JsonElement? Schema { get; init; }
}
