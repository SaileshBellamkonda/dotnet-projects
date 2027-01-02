// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>Who asks a publisher to do something, and which names they may use.</summary>
public sealed record DefinitionCaller
{
	/// <summary>Gets who asks.</summary>
	/// <value>The actor, which is logged and stored.</value>
	public required string Actor { get; init; }

	/// <summary>Gets the name patterns of the caller, as <see cref="WorkflowNamePatterns"/> reads them.</summary>
	/// <value>The patterns, or <see langword="null"/> when the caller is not restricted. An empty list allows nothing.</value>
	public IReadOnlyList<string>? NamePatterns { get; init; }
}
