// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Definitions;

/// <summary>A value that a document gives, either a literal or an expression written as <c>{ "expr": "..." }</c>.</summary>
public sealed record DefinitionValue
{
	/// <summary>Gets the literal.</summary>
	/// <value>The value. <see langword="null"/> is the JSON null, or a value that is an expression.</value>
	public JsonNode? Literal { get; init; }

	/// <summary>Gets the expression.</summary>
	/// <value>A JMESPath expression, or <see langword="null"/> for a literal.</value>
	public string? Expression { get; init; }
}
