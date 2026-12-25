// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Asks when a definition that is not stored would be due.</summary>
public sealed record PreviewWorkflowScheduleRequest
{
	/// <summary>Gets the definition to preview.</summary>
	public required WorkflowScheduleDefinitionModel Definition { get; init; }

	/// <summary>Gets how many due times to return, from 1 to 100.</summary>
	public required int Count { get; init; }
}
