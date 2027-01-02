// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>The delays between repeated attempts, which grow from the first delay up to the longest one.</summary>
public sealed class WorkflowTriggerBackoff
{
	/// <summary>Gets or sets the delay before the first repeat. Defaults to one second.</summary>
	/// <value>The wait before the second attempt, which each further repeat doubles. Above zero; one second by default.</value>
	public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the longest delay. Defaults to one minute.</summary>
	/// <value>The wait that the doubling stops at. Not below <see cref="InitialDelay"/>; one minute by default.</value>
	public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(1);

	// Compared by half, so that doubling a long delay cannot overflow.
	internal TimeSpan After(TimeSpan delay) => delay < MaxDelay / 2 ? delay * 2 : MaxDelay;
}
