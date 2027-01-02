// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>One limit with what runs and waits under it.</summary>
internal sealed record WorkflowLimitStatusResponse
{
	/// <summary>
	/// Gets the definition, or <see langword="null"/> when steps name a limit the hub has not defined, which keeps them
	/// waiting.
	/// </summary>
	public WorkflowLimitDefinition? Definition { get; init; }

	/// <summary>Gets the running and waiting steps, one entry for each key of the limit that has a step queued.</summary>
	public required IReadOnlyList<WorkflowLimitUsage> Usage { get; init; }
}
