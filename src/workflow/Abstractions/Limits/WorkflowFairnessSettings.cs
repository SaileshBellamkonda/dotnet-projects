// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The fairness settings of a task hub.
/// </summary>
/// <remarks>
/// A cap acts whether or not weighted order is on. <see cref="DefaultMaxRunning"/> does not apply to the empty key; a cap
/// that a <see cref="WorkflowFairnessKey"/> states for the empty key does.
/// </remarks>
public sealed record WorkflowFairnessSettings
{
	/// <summary>Gets a value indicating whether ready steps are taken in weighted order between fairness keys.</summary>
	/// <value>Defaults to <see langword="false"/>.</value>
	public bool Enabled { get; init; }

	/// <summary>Gets the weight of a key that has none of its own.</summary>
	/// <value>From <see cref="WorkflowLimitConstants.MIN_WEIGHT"/> to <see cref="WorkflowLimitConstants.MAX_WEIGHT"/>. Defaults to <c>1</c>.</value>
	public int DefaultWeight { get; init; } = WorkflowLimitConstants.MIN_WEIGHT;

	/// <summary>Gets the most steps that a key without a cap of its own has admitted at once.</summary>
	/// <value>Zero or more, or <see langword="null"/>, the default, for no cap.</value>
	public int? DefaultMaxRunning { get; init; }

	/// <summary>Refuses settings that a store cannot keep.</summary>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="DefaultWeight"/> is out of range, or <see cref="DefaultMaxRunning"/> is negative.</exception>
	public void Validate()
	{
		WorkflowLimitConstants.ValidateWeight(DefaultWeight, nameof(DefaultWeight));
		WorkflowLimitConstants.ValidateCap(DefaultMaxRunning, nameof(DefaultMaxRunning));
	}
}
