// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A workflow, entity or step some healthy worker of the task hub can run.</summary>
public sealed record DefinitionResponse
{
	/// <summary>
	/// Gets what it is: <c>Workflow</c>, which can be started, <c>Entity</c>, which can be signalled and called, or
	/// <c>Step</c>, which a workflow schedules.
	/// </summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the JSON Schema of its input, absent when none is known.</summary>
	public JsonElement? InputSchema { get; init; }

	/// <summary>Gets the JSON Schema of its result, absent when none is known.</summary>
	public JsonElement? OutputSchema { get; init; }

	/// <summary>Gets the short name to show for it, absent when it has none.</summary>
	public string? Label { get; init; }

	/// <summary>Gets what it does, absent when nothing says.</summary>
	public string? Description { get; init; }

	/// <summary>Gets how many healthy workers run it.</summary>
	public required int WorkerCount { get; init; }
}
