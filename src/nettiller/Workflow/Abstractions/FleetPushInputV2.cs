// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the input of the <see cref="NetTillerWorkflowConstants.WORKFLOW_FLEET_PUSH_NAME"/> workflow, which rolls a
/// configuration change across many devices.
/// </summary>
/// <param name="Targets">
/// The devices, in rollout order, at most <see cref="NetTillerWorkflowConstants.MAX_FLEET_TARGETS"/>, each with a unique
/// <see cref="DeviceTargetV2.Name"/> (compared ignoring case).
/// </param>
/// <param name="Change">The change and its safety measures, applied to every device.</param>
/// <remarks>
/// <para>
/// The first <see cref="CanaryCount"/> devices are changed one at a time and the rollout halts at the first canary that
/// does not end as <see cref="ConfigPushOutcome.Applied"/> or <see cref="ConfigPushOutcome.AlreadyApplied"/> (so a canary that ends as
/// <see cref="ConfigPushOutcome.Unknown"/> or <see cref="ConfigPushOutcome.NotApplied"/> halts it too). The rest
/// follow in waves of <see cref="WaveSize"/> with <see cref="PauseBetweenWaves"/> between waves (a durable timer), and the
/// rollout stops when the failed share exceeds <see cref="MaxFailurePercent"/>. Each device runs in its own child
/// workflow (<see cref="NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME"/>).
/// </para>
/// <para>
/// Concurrent rollouts that include the same device are not serialized by the workflows; a duplicate name inside one
/// input is rejected.
/// </para>
/// </remarks>
public sealed record FleetPushInputV2(IReadOnlyList<DeviceTargetV2> Targets, ConfigChangeV2 Change) : BaseInput
{
	/// <summary>
	/// Gets or sets the number of devices changed one at a time before the first wave.
	/// </summary>
	/// <value>An integer of at least 0. Defaults to 1.</value>
	public int CanaryCount { get; init; } = 1;

	/// <summary>
	/// Gets or sets the number of devices changed concurrently in one wave.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL"/>.</value>
	public int WaveSize { get; init; } = NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL;

	/// <summary>
	/// Gets or sets the wait before each regular wave, once at least one device has been processed.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 30 seconds.</value>
	public TimeSpan PauseBetweenWaves { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the share of devices, as a percentage of the input list, that may fail before the rollout stops.
	/// </summary>
	/// <value>An integer from 0 to 100; the rollout stops once the failed share is strictly greater. Defaults to 0.</value>
	public int MaxFailurePercent { get; init; }

	/// <summary>
	/// Gets or sets the retry policy for the read-only steps of each device's push.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }

	/// <summary>
	/// Gets or sets the number of devices processed before the workflow continues as new.
	/// </summary>
	/// <value>An integer of at least 1. Defaults to <see cref="NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY"/>.</value>
	public int ContinueAsNewEvery { get; init; } = NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY;

	/// <summary>
	/// Gets or sets the progress carried over from a previous execution. Callers leave it <see langword="null"/>.
	/// </summary>
	/// <value>The summary of the devices already processed, or <see langword="null"/> on the first execution.</value>
	public FleetSummaryV2? Progress { get; init; }
}
