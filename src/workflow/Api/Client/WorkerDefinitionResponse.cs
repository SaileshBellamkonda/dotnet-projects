// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>One workflow or entity a worker runs.</summary>
public sealed record WorkerDefinitionResponse
{
	/// <summary>Gets what it is: <c>Workflow</c> or <c>Entity</c>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }
}
