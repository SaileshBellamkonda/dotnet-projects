// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>The delays between repeated attempts, which grow from the first delay up to the longest one.</summary>
public sealed class WorkflowTriggerBackoff
{
	/// <summary>Gets or sets the delay before the first repeat. Defaults to one second.</summary>
	/// <value>The delay.</value>
	public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the longest delay. Defaults to one minute.</summary>
	/// <value>The delay.</value>
	public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(1);

	// Compared by half, so that doubling a long delay cannot overflow.
	internal TimeSpan After(TimeSpan delay) => delay < MaxDelay / 2 ? delay * 2 : MaxDelay;
}
