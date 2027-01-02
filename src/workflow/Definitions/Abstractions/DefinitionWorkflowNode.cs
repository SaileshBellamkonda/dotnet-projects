// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that calls a code workflow or a published definition.</summary>
public sealed record DefinitionWorkflowNode : DefinitionNode
{
	/// <summary>Gets the workflow name.</summary>
	/// <value>The name of a code workflow, or <c>Definition/{name}</c>.</value>
	public required string Name { get; init; }

	/// <summary>Gets the workflow version.</summary>
	/// <value>The version, or <see langword="null"/> when the document names none.</value>
	public string? Version { get; init; }

	/// <summary>Gets the input of the workflow.</summary>
	/// <value>The value or the expression that gives it, or <see langword="null"/>.</value>
	public DefinitionValue? Input { get; init; }

	/// <summary>Gets the JSON pointers, into the input, of the connection names. The publisher writes them.</summary>
	/// <value>The pointers, with <c>*</c> for array items and dictionary values, or <see langword="null"/> before publishing.</value>
	public IReadOnlyList<string>? ConnectionPaths { get; init; }

	/// <summary>Gets the JSON pointers, into the input, of the secret values. The publisher writes them.</summary>
	/// <value>The pointers, with <c>*</c> for array items and dictionary values, or <see langword="null"/> before publishing.</value>
	public IReadOnlyList<string>? SecretPaths { get; init; }
}
