// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What runs and waits under one fairness key.</summary>
public sealed record WorkflowFairnessUsageResponse
{
	/// <summary>Gets the fairness key.</summary>
	public required string Key { get; init; }

	/// <summary>Gets the weight in effect.</summary>
	public required int Weight { get; init; }

	/// <summary>Gets the running cap in effect, or <see langword="null"/> for no cap.</summary>
	public int? MaxRunning { get; init; }

	/// <summary>Gets how many steps run.</summary>
	public int Running { get; init; }

	/// <summary>Gets how many steps wait.</summary>
	public int Waiting { get; init; }

	/// <summary>Gets when the oldest waiting step was queued, in UTC, or <see langword="null"/> when none waits.</summary>
	public DateTime? OldestWaitingAt { get; init; }
}
