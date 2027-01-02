// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>Something that is wrong with a definition.</summary>
public sealed record DefinitionProblem
{
	/// <summary>Gets the code of the problem.</summary>
	/// <value>One of the <see cref="DefinitionProblemCodes"/>.</value>
	public required string Code { get; init; }

	/// <summary>Gets the id of the node that has the problem.</summary>
	/// <value>The id, or <see langword="null"/> when the problem belongs to no node or the node has no id.</value>
	public string? NodeId { get; init; }

	/// <summary>Gets where in the document the problem is.</summary>
	/// <value>A JSON pointer, or <see langword="null"/> when the problem is not at one place.</value>
	public string? Path { get; init; }

	/// <summary>Gets the description of the problem.</summary>
	/// <value>A sentence for the author of the definition.</value>
	public required string Message { get; init; }
}
