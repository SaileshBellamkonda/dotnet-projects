// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Says which connector to draft from a description.</summary>
public sealed record WorkflowConnectorImportOptions
{
	/// <summary>Gets the name of the connector.</summary>
	/// <value>1 to 64 letters, digits, '-' and '_'.</value>
	public required string Name { get; init; }

	/// <summary>Gets the version of the connector.</summary>
	/// <value>A number from 1, which is the default.</value>
	public int Version { get; init; } = 1;

	/// <summary>Gets the operations to take.</summary>
	/// <value>Patterns over operation ids or paths; empty takes every operation.</value>
	public IReadOnlyList<string> Operations { get; init; } = [];
}
