// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that sets variables.</summary>
public sealed record DefinitionSetNode : DefinitionNode
{
	/// <summary>Gets the expression of each variable, by variable name.</summary>
	/// <value>JMESPath expressions by name.</value>
	public required IReadOnlyDictionary<string, string> Values { get; init; }
}
