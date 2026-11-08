// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Shorthands for the PortDown orchestration on a <see cref="DtfxHost"/>: run it to the end, or start it and watch its history, so that a test can act on the device when the
/// orchestration reaches a point of its own (a durable timer), without counting reads.
/// </summary>
internal static class PortDownOperations
{
	/// <summary>The longest a PortDown run may take: a platform whose driver pauses for seconds in every session, with a commit that is read back for a minute, needs minutes.</summary>
	public static readonly TimeSpan Deadline = TimeSpan.FromMinutes(5);

	/// <summary>Runs the PortDown orchestration to the end.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static async Task<DtfxRun<PortDownResultV2>> RunPortDownAsync(this DtfxHost host, PortDownInputV2 input, CancellationToken cancellationToken)
	{
		OrchestrationInstance instance = await host.StartPortDownAsync(input);
		return await host.WaitAsync<PortDownResultV2>(instance, Deadline, cancellationToken);
	}

	/// <summary>Starts the PortDown orchestration without waiting for it.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <returns>The instance.</returns>
	public static Task<OrchestrationInstance> StartPortDownAsync(this DtfxHost host, PortDownInputV2 input) =>
		host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);

	/// <summary>Waits for a started PortDown orchestration to finish.</summary>
	/// <param name="host">The host.</param>
	/// <param name="instance">The instance.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<PortDownResultV2>> WaitPortDownAsync(this DtfxHost host, OrchestrationInstance instance, CancellationToken cancellationToken) =>
		host.WaitAsync<PortDownResultV2>(instance, Deadline, cancellationToken);

	/// <summary>
	/// Waits until the orchestration itself (not a child push) has created a number of durable timers, which is how a test learns that the orchestration is now waiting out its
	/// hold-down or its stabilization period. The timer fires only after the period, so a test that acts at once acts before the orchestration looks at the device again.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="instance">The instance.</param>
	/// <param name="timers">The number of timers to wait for.</param>
	/// <param name="who">Whose run it is (the platform), for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the timer has been created; it fails at once, naming <paramref name="who"/>, when the orchestration ended without creating it.</returns>
	public static async Task WaitForTimerAsync(this DtfxHost host, OrchestrationInstance instance, int timers, string who, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		ArgumentNullException.ThrowIfNull(instance);

		await DtfxHost.UntilAsync(
			async () =>
			{
				if (await host.GetStateAsync(instance.InstanceId) is not { } state)
				{
					return false;
				}

				if (DtfxHistory.Parse(await host.GetHistoryAsync(state.OrchestrationInstance)).Count(DtfxHistory.TIMER_CREATED) >= timers)
				{
					return true;
				}

				if (state.OrchestrationStatus is OrchestrationStatus.Completed or OrchestrationStatus.Failed or OrchestrationStatus.Terminated or OrchestrationStatus.Canceled)
				{
					throw new Xunit.Sdk.XunitException($"{who}: the orchestration {instance.InstanceId} ended {state.OrchestrationStatus} before it created timer {timers}. Output: {state.Output}");
				}

				return false;
			},
			TimeSpan.FromSeconds(60),
			$"{who}: the orchestration {instance.InstanceId} to create timer {timers}",
			cancellationToken);
	}
}
