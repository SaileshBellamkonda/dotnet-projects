// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Tuning for the approval gate delivery registered by <see cref="WorkflowServiceCollectionExtensions.AddWorkflowApprovalGate"/>.
/// </summary>
public sealed class WorkflowApprovalGateOptions
{
	/// <summary>Gets or sets the maximum number of notices delivered at once. Defaults to twenty.</summary>
	public int MaxConcurrentNotices { get; set; } = 20;

	/// <summary>Gets or sets the delay before a failed delivery is first made again. Defaults to one second.</summary>
	public TimeSpan RetryDelayBase { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the longest the delay between attempts grows to. Defaults to five minutes.</summary>
	public TimeSpan RetryDelayMax { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the maximum time a graceful host stop waits for deliveries in flight. Defaults to thirty seconds.</summary>
	public TimeSpan GracefulStopTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
