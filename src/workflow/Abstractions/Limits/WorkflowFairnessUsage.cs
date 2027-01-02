// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The steps one fairness key has at the moment of the read, with the weight and cap that apply to it.
/// </summary>
public sealed record WorkflowFairnessUsage
{
	/// <summary>Gets the fairness key.</summary>
	/// <value>The key; the empty string for the work that has none.</value>
	public required string Key { get; init; }

	/// <summary>Gets the weight that applies to the key, its own or the default of the hub.</summary>
	/// <value>From <see cref="WorkflowLimitConstants.MIN_WEIGHT"/> to <see cref="WorkflowLimitConstants.MAX_WEIGHT"/>.</value>
	public required int Weight { get; init; }

	/// <summary>Gets the running cap that applies to the key, its own or the default of the hub.</summary>
	/// <value>Zero or more, or <see langword="null"/> when the key has no cap.</value>
	public int? MaxRunning { get; init; }

	/// <summary>Gets how many steps are admitted, whether or not a worker holds them yet.</summary>
	/// <value>Zero or more.</value>
	public int Running { get; init; }

	/// <summary>Gets how many steps wait to be admitted.</summary>
	/// <value>Zero or more.</value>
	public int Waiting { get; init; }

	/// <summary>Gets when the oldest waiting step was queued.</summary>
	/// <value>A UTC instant, or <see langword="null"/> when none waits.</value>
	public DateTime? OldestWaitingAt { get; init; }
}
