// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Names a request to start an instance of a schedule now.</summary>
public sealed record TriggerWorkflowScheduleRequest
{
	/// <summary>Gets an id of the request, so that a repeat starts nothing while the instance exists, or <see langword="null"/> for a new one.</summary>
	public string? RequestId { get; init; }
}
