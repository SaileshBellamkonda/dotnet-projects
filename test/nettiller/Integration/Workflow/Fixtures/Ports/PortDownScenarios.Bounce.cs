// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

internal static partial class PortDownScenarios
{
	#region Bounce

	/// <summary>
	/// A port that is administratively up and down at the link is bounced and ends as <see cref="PortDownOutcome.Restored"/>: the device received the platform's shutdown lines and then
	/// its no-shutdown lines, in that order (inside the platform's configuration-mode wrapper), a commit-model platform committed each of them, and the table shows the port up. The
	/// secrecy invariant holds over the history of every instance of the run and over the worker's log.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task RestoredAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Restored, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		Assert.Equal(PortState.Up, result.FinalState);
		Assert.Equal(1, result.BounceAttempts);
		Assert.False(result.RequiresOperator, platform.Key);
		AssertBounced(rig, platform.LongName);
		await AssertNoSecretsAsync(host, run);
	}

	/// <summary>
	/// The same bounce through the abbreviation the platform accepts, with the full name given too: the commands carry the name as supplied, the device's own name for the port is
	/// read from the status output, and the second input, which the device reports under the same name, ends as <see cref="PortDownOutcome.Duplicate"/> and is not processed.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task ShortNameAndDuplicateAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		string shortName = platform.ShortName ?? throw new InvalidOperationException($"{platform.Key} has no abbreviation.");
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(shortName, platform.LongName), cancellationToken);

		// Assert
		PortDownResultV2 device = run.Completed;
		Assert.True(device.Outcome == DeviceOutcome.Succeeded, Why(platform, device));
		Assert.True(device.Interfaces.Count == 2, $"{platform.Key}: {Why(platform, device)}");
		PortDownInterfaceResultV2 restored = device.Interfaces[0];
		PortDownInterfaceResultV2 duplicate = device.Interfaces[1];
		AssertOutcome(platform, PortDownOutcome.Restored, restored);
		Assert.Equal(shortName, restored.Interface);
		Assert.Equal(platform.LongName, restored.DeviceInterface);
		AssertOutcome(platform, PortDownOutcome.Duplicate, duplicate);
		Assert.Equal(platform.LongName, duplicate.Interface);
		Assert.Equal(platform.LongName, duplicate.DeviceInterface);
		AssertBounced(rig, shortName);
		await AssertNoSecretsAsync(host, run);
	}

	/// <summary>The port stays down after the bounce (the fault outlives the <c>no shutdown</c>): the run ends as <see cref="PortDownOutcome.StillDown"/> after the one attempt it was given.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task StillDownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
		rig.State.NoShutdown = NoShutdownEffect.KeepsFault;

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.StillDown, result);
		Assert.Equal(1, result.BounceAttempts);
		Assert.Equal(PortState.OperDown, result.FinalState);
		AssertBounced(rig, platform.LongName, expectUp: false);
	}

	/// <summary>
	/// The port comes up after the bounce and drops again while the workflow waits out the stabilization period (the test thread drops it when the history shows that timer):
	/// the run ends as <see cref="PortDownOutcome.Flapping"/>.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task FlappingAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange: no hold-down and no bounce delay, and a port that comes up at once, so the first timer of the workflow is the stabilization period.
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
		PortDownInputV2 input = rig.Input(platform.LongName) with { StabilizationPeriod = _watchedPeriod };

		// Act
		WorkflowInstanceId instance = await host.StartPortDownAsync(input);
		await host.WaitForTimerAsync(instance, 1, platform.Key, cancellationToken);
		rig.State.SetCarrier(platform.LinuxName, present: false);
		WorkflowRun<PortDownResultV2> run = await host.WaitPortDownAsync(instance, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Flapping, result);
		Assert.Equal(1, result.BounceAttempts);
		Assert.Equal(PortState.OperDown, result.FinalState);
		AssertBounced(rig, platform.LongName, expectUp: false);
	}

	/// <summary>
	/// The port comes back on its own while the workflow waits out the hold-down (the test thread brings the link up when the history shows that timer): the run ends as
	/// <see cref="PortDownOutcome.RecoveredWithoutAction"/> and the device is sent nothing.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task RecoveredWithoutActionAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
		PortDownInputV2 input = rig.Input(platform.LongName) with { HoldDown = _watchedPeriod };

		// Act
		WorkflowInstanceId instance = await host.StartPortDownAsync(input);
		await host.WaitForTimerAsync(instance, 1, platform.Key, cancellationToken);
		rig.State.SetCarrier(platform.LinuxName, present: true);
		WorkflowRun<PortDownResultV2> run = await host.WaitPortDownAsync(instance, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.RecoveredWithoutAction, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		Assert.Equal(PortState.Up, result.FinalState);
		AssertNothingConfigured(rig);
	}

	/// <summary>A dry run ends as <see cref="PortDownOutcome.Planned"/> with the lines of the profile as the planned commands, and sends the device nothing.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task PlannedAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Planned, result);
		Assert.True(platform.Bounce(platform.LongName).SequenceEqual(result.PlannedCommands ?? []), $"{platform.Key}: planned {string.Join(" | ", result.PlannedCommands ?? [])}");
		AssertNothingConfigured(rig);
	}

	#endregion
}
