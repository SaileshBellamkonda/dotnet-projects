// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>One case of a <see cref="DefinitionSwitchNode"/>.</summary>
public sealed record DefinitionSwitchCase
{
	/// <summary>Gets the condition.</summary>
	/// <value>A JMESPath expression.</value>
	public required string When { get; init; }

	/// <summary>Gets the nodes of the case.</summary>
	/// <value>The nodes.</value>
	public required IReadOnlyList<DefinitionNode> Body { get; init; }
}
