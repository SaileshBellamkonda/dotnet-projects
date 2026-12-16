// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A workflow or entity some healthy worker of the task hub can run.</summary>
public sealed record DefinitionResponse
{
	/// <summary>Gets what it is: <c>Workflow</c>, which can be started, or <c>Entity</c>, which can be signalled and called.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the JSON Schema of its input, absent when none is known.</summary>
	public JsonElement? InputSchema { get; init; }

	/// <summary>Gets how many healthy workers run it.</summary>
	public required int WorkerCount { get; init; }
}
