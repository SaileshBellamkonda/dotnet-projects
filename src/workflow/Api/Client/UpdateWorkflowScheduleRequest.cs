// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Replaces the definition of a schedule.</summary>
public sealed record UpdateWorkflowScheduleRequest
{
	/// <summary>Gets the revision the schedule was read at.</summary>
	public required long Revision { get; init; }

	/// <summary>Gets the new definition. Its id is that of the schedule.</summary>
	public required WorkflowScheduleDefinitionModel Definition { get; init; }
}
