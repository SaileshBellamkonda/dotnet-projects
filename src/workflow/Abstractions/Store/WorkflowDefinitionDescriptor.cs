// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>One workflow or entity a worker can run, and what its input looks like when that is known.</summary>
public sealed record WorkflowDefinitionDescriptor
{
	/// <summary>Gets what sort of thing this describes.</summary>
	public required WorkflowDefinitionKind Kind { get; init; }

	/// <summary>Gets the name it is registered under.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the version it is registered under, or <see langword="null"/> for an unversioned registration.</summary>
	/// <remarks>An entity never has one.</remarks>
	public string? Version { get; init; }

	/// <summary>Gets the JSON Schema of its input as JSON text, or <see langword="null"/> when none is known.</summary>
	public string? InputSchema { get; init; }
}
