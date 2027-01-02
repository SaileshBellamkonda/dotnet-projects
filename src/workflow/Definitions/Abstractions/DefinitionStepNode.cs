// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>A node that calls a step.</summary>
public sealed record DefinitionStepNode : DefinitionNode
{
	/// <summary>Gets the step name.</summary>
	/// <value>The step name.</value>
	public required string Name { get; init; }

	/// <summary>Gets the step version.</summary>
	/// <value>The version, or <see langword="null"/> when the document names none.</value>
	public string? Version { get; init; }

	/// <summary>Gets the arguments by parameter name.</summary>
	/// <value>The arguments, empty when the document gives none.</value>
	public IReadOnlyDictionary<string, DefinitionValue> Args { get; init; } = new Dictionary<string, DefinitionValue>();

	/// <summary>Gets the retry settings.</summary>
	/// <value>The settings, or <see langword="null"/> for no retry.</value>
	public DefinitionRetry? Retry { get; init; }

	/// <summary>Gets the time an attempt may take.</summary>
	/// <value>The time, or <see langword="null"/>.</value>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the nodes that run when the step fails.</summary>
	/// <value>The nodes, empty when the failure is not caught.</value>
	public IReadOnlyList<DefinitionNode> Catch { get; init; } = [];

	/// <summary>Gets the parameter names in the order of the step, which the publisher writes.</summary>
	/// <value>The names, or <see langword="null"/> before publishing.</value>
	public IReadOnlyList<string>? Parameters { get; init; }

	/// <summary>Gets the JSON pointers, into the argument list, of the connection names. The publisher writes them.</summary>
	/// <value>The pointers, with <c>*</c> for array items and dictionary values, or <see langword="null"/> before publishing.</value>
	public IReadOnlyList<string>? ConnectionPaths { get; init; }

	/// <summary>Gets the JSON pointers, into the argument list, of the secret values. The publisher writes them.</summary>
	/// <value>The pointers, with <c>*</c> for array items and dictionary values, or <see langword="null"/> before publishing.</value>
	public IReadOnlyList<string>? SecretPaths { get; init; }
}
