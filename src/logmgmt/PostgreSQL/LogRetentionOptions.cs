// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>Controls the removal of old months of stored logs.</summary>
/// <remarks>A dropped month is gone; only a backup brings it back. Start with <see cref="DryRun"/>.</remarks>
public sealed class LogRetentionOptions
{
	/// <summary>Gets or sets whether the service runs.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets how many months before the current one (UTC) are kept.</summary>
	/// <value>At least 1; 12 by default. Older months without a legal hold are dropped.</value>
	public int KeepMonths { get; set; } = 12;

	/// <summary>Gets or sets whether a run only logs what it would do.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool DryRun { get; set; }

	/// <summary>Gets or sets whether a month is kept until checkpoints cover every row of it.</summary>
	/// <value>
	/// <see langword="false"/> by default. It needs the checkpoint registration; a checkpoint service that stands still
	/// then keeps the months it has not sealed.
	/// </value>
	public bool RequireCheckpointBeforeDrop { get; set; }

	/// <summary>Gets or sets the time between two runs; the first one is at start.</summary>
	/// <value>More than zero and at most 31 days; one day by default.</value>
	public TimeSpan Interval { get; set; } = TimeSpan.FromDays(1);

	/// <summary>Gets or sets the longest a statement waits for a lock before the month is left to the next run.</summary>
	/// <value>From 1 millisecond to 1 day; 5 seconds by default.</value>
	public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets the name under which the history records what the service did.</summary>
	/// <value>1 to 255 characters; <c>retention</c> by default.</value>
	public string Actor { get; set; } = "retention";
}
