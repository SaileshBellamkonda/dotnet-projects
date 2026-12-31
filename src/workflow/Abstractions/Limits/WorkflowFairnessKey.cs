// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The weight and running cap configured for one fairness key of a task hub.
/// </summary>
public sealed record WorkflowFairnessKey
{
	/// <summary>Gets the fairness key, a tenant id that the host chose.</summary>
	/// <value>
	/// At most <see cref="WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH"/> characters; the empty string is the work that has
	/// no key. It is stored and shown in clear text, also when payload encryption is on.
	/// </value>
	public required string Key { get; init; }

	/// <summary>Gets the share of step starts of this key against the other keys.</summary>
	/// <value>From <see cref="WorkflowLimitConstants.MIN_WEIGHT"/> to <see cref="WorkflowLimitConstants.MAX_WEIGHT"/>, or <see langword="null"/> for <see cref="WorkflowFairnessSettings.DefaultWeight"/>.</value>
	public int? Weight { get; init; }

	/// <summary>Gets the most steps of this key that are admitted at once.</summary>
	/// <value>Zero or more, or <see langword="null"/> for <see cref="WorkflowFairnessSettings.DefaultMaxRunning"/>.</value>
	public int? MaxRunning { get; init; }

	/// <summary>Refuses a configuration that a store cannot keep.</summary>
	/// <exception cref="ArgumentException"><see cref="Key"/> is <see langword="null"/> or too long.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="Weight"/> is out of range, or <see cref="MaxRunning"/> is negative.</exception>
	public void Validate()
	{
		WorkflowLimitConstants.ValidateFairnessKey(Key, nameof(Key));
		if (Weight is int weight)
		{
			WorkflowLimitConstants.ValidateWeight(weight, nameof(Weight));
		}

		WorkflowLimitConstants.ValidateCap(MaxRunning, nameof(MaxRunning));
	}
}
