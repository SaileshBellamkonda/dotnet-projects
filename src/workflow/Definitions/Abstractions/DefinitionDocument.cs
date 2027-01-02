// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Definitions;

/// <summary>A workflow definition as a document.</summary>
public sealed record DefinitionDocument
{
	/// <summary>Gets the version of the document format.</summary>
	/// <value>1 for the current format.</value>
	public required int Format { get; init; }

	/// <summary>Gets the name of the definition.</summary>
	/// <value>The name of the definition.</value>
	public required string Name { get; init; }

	/// <summary>Gets the description.</summary>
	/// <value>The description, or <see langword="null"/>.</value>
	public string? Description { get; init; }

	/// <summary>Gets the JSON Schema subset of the run input, for start forms.</summary>
	/// <value>The schema, or <see langword="null"/>.</value>
	public JsonObject? Input { get; init; }

	/// <summary>Gets the nodes that run in order.</summary>
	/// <value>The top level nodes.</value>
	public required IReadOnlyList<DefinitionNode> Body { get; init; }

	/// <summary>Gets the expression that gives the output of a run.</summary>
	/// <value>The expression, or <see langword="null"/>.</value>
	public string? Output { get; init; }

	/// <summary>Gets the sub-definition depth that the publisher records. A caller does not give it.</summary>
	/// <value>1 plus the depth of the deepest called definition, or <see langword="null"/> before publishing.</value>
	public int? Depth { get; init; }
}
