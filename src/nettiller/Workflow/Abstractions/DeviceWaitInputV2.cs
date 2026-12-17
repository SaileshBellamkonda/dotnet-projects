// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the input of the <see cref="NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_NAME"/> workflow, which polls
/// a device until it accepts connections or a deadline passes.
/// </summary>
/// <param name="Target">The device to poll. Its <see cref="DeviceTargetV2.ServiceKey"/> selects the credential domain.</param>
/// <remarks>
/// <para>
/// The workflow returns a <see cref="DeviceProbeResultV2"/>. <see cref="DeviceProbeResultV2.Connected"/> is
/// <see langword="false"/> when the deadline passed (the result is the last probe) or when a probe failed with a
/// non-retriable error such as <see cref="DeviceErrorCodes.AUTH_FAILED"/>, because waiting longer cannot fix it.
/// <see cref="DeviceProbeResultV2.Duration"/> is the total time waited.
/// </para>
/// <para>
/// The waits between probes are durable timers computed from <see cref="Interval"/>, <see cref="BackoffCoefficient"/>,
/// and <see cref="MaxInterval"/> without jitter, so the schedule is identical on every replay.
/// </para>
/// </remarks>
public sealed record DeviceWaitInputV2(DeviceTargetV2 Target) : BaseInput
{
	/// <summary>
	/// Gets or sets how long to keep polling before giving up.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 10 minutes.</value>
	public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(10);

	/// <summary>
	/// Gets or sets the delay after the first failed probe.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 10 seconds.</value>
	public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(10);

	/// <summary>
	/// Gets or sets the factor by which the delay grows after each failed probe.
	/// </summary>
	/// <value>A number of at least 1. Defaults to 1.5.</value>
	public double BackoffCoefficient { get; init; } = 1.5;

	/// <summary>
	/// Gets or sets the longest delay between two probes.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to one minute.</value>
	public TimeSpan MaxInterval { get; init; } = TimeSpan.FromMinutes(1);
}
