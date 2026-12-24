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

	/// <summary>Gets the JSON Schema of its output as JSON text, or <see langword="null"/> when none is known.</summary>
	public string? OutputSchema { get; init; }

	/// <summary>Gets the short name to show for it, or <see langword="null"/> when there is none.</summary>
	public string? Label { get; init; }

	/// <summary>Gets what it does, or <see langword="null"/> when nothing says so.</summary>
	public string? Description { get; init; }

	/// <summary>Gets a value indicating whether the input schema marks every member that names a connection and every secret one.</summary>
	public bool ConnectionsMarked { get; init; }
}
