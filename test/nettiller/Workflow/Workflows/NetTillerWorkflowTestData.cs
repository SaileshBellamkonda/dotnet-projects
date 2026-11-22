// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Shared builders for the workflow tests.
/// </summary>
internal static class NetTillerWorkflowTestData
{
	/// <summary>A retry policy with millisecond waits, so retries run in no perceptible time on the harness's virtual clock.</summary>
	public static readonly DeviceRetryPolicyV2 FastRetry = new()
	{
		MaxAttempts = 3,
		FirstInterval = TimeSpan.FromMilliseconds(20),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromMilliseconds(50),
	};

	/// <summary>A command run of one read-only command.</summary>
	public static CommandRunSpecV2 ShowSpec { get; } = new(["show version"]);

	/// <summary>A verification that passes once the device's configuration contains the NTP line.</summary>
	public static ConfigVerifyV2 NtpVerify { get; } = new(["show running-config"], ["ntp server 10\\.0\\.0\\.1"])
	{
		Timeout = TimeSpan.FromSeconds(30),
		Interval = TimeSpan.FromMilliseconds(20),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromMilliseconds(50),
	};

	/// <summary>The change every push test applies.</summary>
	public static ConfigChangeV2 NtpChange { get; } = new(["ntp server 10.0.0.1"])
	{
		Verify = NtpVerify,
		RollbackCommands = ["no ntp server 10.0.0.1"],
	};

	/// <summary>Creates a target whose host equals its name, so the fake fleet finds the device by name.</summary>
	/// <param name="name">The device name and host.</param>
	/// <param name="serviceKey">The credential domain, or <see langword="null"/>.</param>
	/// <returns>The target.</returns>
	public static DeviceTargetV2 Target(string name, string? serviceKey = null) => new(name, name, ServiceKey: serviceKey);

	/// <summary>Creates <c>count</c> targets named <c>{prefix}1</c> to <c>{prefix}count</c>.</summary>
	/// <param name="count">How many.</param>
	/// <param name="prefix">The name prefix.</param>
	/// <returns>The targets, in order.</returns>
	public static DeviceTargetV2[] Targets(int count, string prefix = "r") => [.. Enumerable.Range(1, count).Select(index => Target(prefix + index.ToString(CultureInfo.InvariantCulture)))];

	/// <summary>Counts the timers in a history.</summary>
	/// <param name="history">The history.</param>
	/// <returns>The number of timers created.</returns>
	public static int TimerCount(IReadOnlyList<WorkflowEvent> history) => history.OfType<TimerCreatedRecord>().Count();

	/// <summary>Counts the sub-workflows a history started.</summary>
	/// <param name="history">The history.</param>
	/// <returns>The number of sub-workflows created.</returns>
	public static int ChildCount(IReadOnlyList<WorkflowEvent> history) => history.OfType<SubWorkflowCreatedRecord>().Count();
}
