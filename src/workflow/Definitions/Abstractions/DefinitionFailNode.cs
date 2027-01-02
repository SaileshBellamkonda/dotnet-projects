// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that fails the run.</summary>
public sealed record DefinitionFailNode : DefinitionNode
{
	/// <summary>Gets the message of the failure.</summary>
	/// <value>The text or the expression that gives it.</value>
	public required DefinitionValue Message { get; init; }
}
