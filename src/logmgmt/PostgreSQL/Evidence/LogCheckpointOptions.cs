// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Controls how entries are sealed into checkpoints.</summary>
public sealed class LogCheckpointOptions
{
	/// <summary>Gets or sets the length of a window of arrival time.</summary>
	/// <value>From 1 minute to 1 day; 15 minutes by default.</value>
	public TimeSpan WindowLength { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets how long after its end a window is sealed.</summary>
	/// <value>
	/// Up to 1 day; 15 minutes by default. An entry written by a transaction that takes longer is reported later as added.
	/// </value>
	public TimeSpan GracePeriod { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets the time between two runs; the first one is at start.</summary>
	/// <value>More than zero and at most 1 day; 1 minute by default.</value>
	public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);
}
