// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The scenario matrix of the PortDown simulation: one method per scenario, each running the real workflow against a <see cref="PortRig"/> of one
/// <see cref="PortPlatformCase"/> and asserting the outcome, the ordered configuration lines the device received, and what the interface table did. The test classes of the
/// platform groups call these methods from theories, so a platform added to <see cref="PortPlatformCase.All"/> is covered by adding its key to the group's theory data.
/// </summary>
/// <remarks>
/// <para>
/// Every message names the platform, so a failing row says which vendor broke. The scenarios never assert a whole transcript: terminal set-up, guard reads and verification
/// polls are not part of what they check. Timing is driven by the workflow's own durable timers, observed in its history; nothing sleeps and nothing counts status reads.
/// </para>
/// <para>
/// The honest limit: the status text is ours (see <see cref="PortStatusRenderer"/>), so these scenarios prove the workflow, the steps, the drivers, configuration-mode
/// wrapping, commit handling and policy end to end for each vendor, not that the classifier's patterns match what a real device prints.
/// </para>
/// </remarks>
internal static class PortDownScenarios
{
	/// <summary>The hold-down and the stabilization period of the scenarios that act on the device while the workflow waits: long enough for the test thread to see the timer.</summary>
	private static readonly TimeSpan _watchedPeriod = TimeSpan.FromSeconds(5);

	#region Classification

	/// <summary>A port that is up ends as <see cref="PortDownOutcome.AlreadyUp"/> and nothing is configured.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task AlreadyUpAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform, PortCondition.Up);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownResultV2 device = run.Completed;
		PortDownInterfaceResultV2 result = Single(platform, device);
		AssertOutcome(platform, PortDownOutcome.AlreadyUp, result);
		Assert.Equal(PortState.Up, result.InitialState);
		Assert.Equal(PortState.Up, result.FinalState);
		Assert.Equal(platform.ReportsDeviceName ? platform.LongName : null, result.DeviceInterface);
		Assert.Equal(platform.DeviceType, device.DeviceType);
		Assert.False(device.DeviceTypeDetected, platform.Key);
		AssertNothingConfigured(rig);
	}

	/// <summary>A port the device does not have ends as <see cref="PortDownOutcome.NotFound"/> and nothing is configured.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task NotFoundAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform, PortCondition.Up);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.MissingName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.NotFound, result);
		Assert.Equal(PortState.NotFound, result.InitialState);
		AssertNothingConfigured(rig);
	}

	/// <summary>A port somebody shut down ends as <see cref="PortDownOutcome.SkippedAdminDown"/>: it is left as found.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedAdminDownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform, PortCondition.AdminDown);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedAdminDown, result);
		Assert.Equal(PortState.AdminDown, result.InitialState);
		Assert.False(result.RequiresOperator, platform.Key);
		AssertNothingConfigured(rig);
	}

	/// <summary>A port the platform shut down for a violation ends as <see cref="PortDownOutcome.ErrDisabled"/>, for an operator: it is never bounced.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task ErrDisabledAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform, PortCondition.ErrDisabled);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.ErrDisabled, result);
		Assert.Equal(PortState.ErrDisabled, result.InitialState);
		Assert.True(result.RequiresOperator, platform.Key);
		AssertNothingConfigured(rig);
	}

	/// <summary>
	/// With diagnosis only, a port that is down ends as <see cref="PortDownOutcome.Diagnosed"/> and the diagnostic commands of the profile ran, each for the port, in order. PAN-OS and
	/// FortiOS, whose state is always unknown, end the same way. The diagnostic outputs are kept in the history, so the secrecy invariant is checked here too.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task DiagnosedAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { Actions = PortDownActions.Diagnose }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Diagnosed, result);
		IReadOnlyList<DeviceCommandResultV2> diagnostics = result.Diagnostics ?? throw new Xunit.Sdk.XunitException($"{platform.Key}: no diagnostics.");
		Assert.True(
			platform.Diagnostics(platform.LongName).SequenceEqual(diagnostics.Select(static diagnostic => diagnostic.Command)),
			$"{platform.Key}: the diagnostics ran {string.Join(" | ", diagnostics.Select(static diagnostic => diagnostic.Command))}");
		foreach (DeviceCommandResultV2 diagnostic in diagnostics)
		{
			Assert.True(diagnostic.IsSuccess(), $"{platform.Key}: {diagnostic.Command} failed with {diagnostic.ErrorCode}.");
			Assert.True(
				(diagnostic.Output ?? string.Empty).Contains(PortStatusRenderer.DIAGNOSTIC_MARKER, StringComparison.Ordinal) || (diagnostic.Output ?? string.Empty).Contains(platform.LongName, StringComparison.Ordinal),
				$"{platform.Key}: {diagnostic.Command} was not answered from the table: {diagnostic.Output}");
		}

		AssertNothingConfigured(rig);
		await AssertNoSecretsAsync(host, run);
	}

	/// <summary>
	/// PortDown only diagnoses PAN-OS and FortiOS: asked to remediate, it cannot classify the port, ends as <see cref="PortDownOutcome.Unverifiable"/> and sends no configuration.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task NotRemediableAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { Actions = PortDownActions.DiagnoseAndRemediate }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Unverifiable, result);
		Assert.Equal(PortState.Unknown, result.InitialState);
		Assert.Equal(platform.DiagnosticCommands.Count, result.Diagnostics?.Count ?? -1);
		AssertNothingConfigured(rig);
	}

	/// <summary>The status text of <see cref="UnknownStateAsync"/>: a notice that says nothing about the port, on any platform.</summary>
	private static readonly string[] _unrelatedStatusText = ["Maintenance window starts at 02:00.", "Contact the network team."];

	/// <summary>
	/// A status command that answers with a text no pattern of the platform recognises leaves the port in an unknown state: PortDown does not read it as down, ends the port as
	/// <see cref="PortDownOutcome.Unverifiable"/>, and sends the device no configuration (a bounce on the strength of a text that says nothing would be a guess).
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task UnknownStateAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		rig.Faults.StatusText = _unrelatedStatusText;

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Unverifiable, result);
		Assert.Equal(PortState.Unknown, result.InitialState);
		AssertNothingConfigured(rig);
	}

	#endregion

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
		using PortRig rig = PortRig.Create(platform);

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
		using PortRig rig = PortRig.Create(platform);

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
		using PortRig rig = PortRig.Create(platform);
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
		using PortRig rig = PortRig.Create(platform);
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
		using PortRig rig = PortRig.Create(platform);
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
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Planned, result);
		Assert.True(platform.Bounce(platform.LongName).SequenceEqual(result.PlannedCommands ?? []), $"{platform.Key}: planned {string.Join(" | ", result.PlannedCommands ?? [])}");
		AssertNothingConfigured(rig);
	}

	#endregion

	#region Policy

	/// <summary>A protected port (a management or loopback name) that is down is never bounced, even where an allow pattern would let it: <see cref="PortDownOutcome.SkippedByPolicy"/>.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedByBuiltInDenyListAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.ProtectedName) with { AllowPatterns = [".*"] }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		AssertNothingConfigured(rig);
	}

	/// <summary>A port that a deny pattern of the caller names is not bounced, and a dry run does not plan it either.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedByDenyPatternAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		PortDownInputV2 input = rig.Input(platform.LongName) with { DenyPatterns = [$"^{Regex.Escape(platform.LongName)}$"], DryRun = true };

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		Assert.Null(result.PlannedCommands);
		AssertNothingConfigured(rig);
	}

	/// <summary>When the caller supplies allow patterns and none matches the port, the port is not bounced.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedByAllowListMissAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { AllowPatterns = ["^no-such-port$"] }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		AssertNothingConfigured(rig);
	}

	/// <summary>A Linux host is never bounced unless the caller names the interface in an allow pattern.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedWithoutExplicitAllowAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { AllowPatterns = null }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedByPolicy, result);
		AssertNothingConfigured(rig);
	}

	/// <summary>
	/// A platform with a shared candidate (Junos) is not bounced without the opt-in: <see cref="PortDownOutcome.SkippedRequiresOptIn"/> and no configuration is sent. A dry run still
	/// plans the commands, so the caller sees what the opt-in would do.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task SkippedRequiresOptInAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		PortDownInputV2 input = rig.Input(platform.LongName) with { AllowSharedCandidateCommit = false };

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(input, cancellationToken);
		WorkflowRun<PortDownResultV2> dryRun = await host.RunPortDownAsync(input with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedRequiresOptIn, result);
		Assert.Null(result.PlannedCommands);
		PortDownInterfaceResultV2 planned = Single(platform, dryRun.Completed);
		AssertOutcome(platform, PortDownOutcome.SkippedRequiresOptIn, planned);
		Assert.True(platform.Bounce(platform.LongName).SequenceEqual(planned.PlannedCommands ?? []), $"{platform.Key}: planned {string.Join(" | ", planned.PlannedCommands ?? [])}");
		AssertNothingConfigured(rig);
	}

	#endregion

	#region Faults

	/// <summary>
	/// The device refuses the shutdown line with its own error text. The expectation depends on the platform: a platform whose driver has a default error pattern rejects the push and
	/// rolls back, which ends the bounce as <see cref="PortDownOutcome.RemediationFailed"/> with <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>; Linux has no default error pattern
	/// and PortDown sets none, so the refusal is caught only by the verification, which ends the bounce with <see cref="DeviceErrorCodes.VERIFY_FAILED"/>. Either way the port is left
	/// as it was found and nothing is committed.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task RejectedShutdownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		rig.Faults.RejectShutdown = true;

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.RemediationFailed, result);
		Assert.Equal(platform.RejectedShutdownErrorCode, result.ErrorCode);
		Assert.True(result.RequiresOperator == platform.RejectedShutdownRequiresOperator, $"{platform.Key}: requires operator is {result.RequiresOperator}");
		Assert.Equal(1, result.BounceAttempts);
		Assert.Contains(platform.RejectedShutdownLine, rig.Log.ConfigLines);
		InterfaceStatus status = rig.State.Read(platform.LinuxName);
		Assert.True(status.AdminUp && !status.LowerUp, $"{platform.Key}: the port was not left as found: {status}");
		Assert.DoesNotContain("down", string.Join(' ', rig.State.AdminChanges), StringComparison.Ordinal);
		Assert.Equal(0, rig.Log.CommitsExecuted);
	}

	/// <summary>
	/// The connection drops at the commit of the shutdown before the device has seen it: the push cannot tell, reads the device back until its window ends, and finds the change
	/// absent. The bounce ends as <see cref="PortDownOutcome.RemediationFailed"/> for an operator, with <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, nothing is retried, and
	/// the table shows the port as it was.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task CommitLostBeforeApplyOnShutdownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		rig.Faults.LoseCommit(1, CommitLoss.BeforeApply);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.RemediationFailed, result);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.True(result.RequiresOperator, platform.Key);
		Assert.Equal(1, result.BounceAttempts);
		Assert.Empty(rig.State.AdminChanges);
		InterfaceStatus status = rig.State.Read(platform.LinuxName);
		Assert.True(status.AdminUp && !status.LowerUp, $"{platform.Key}: the table does not show the port as it was: {status}");
		Assert.Equal(1, rig.Log.CommitAttempts);
		Assert.Equal(0, rig.Log.CommitsExecuted);
	}

	/// <summary>
	/// The shutdown commits, then the connection drops before the device confirms it: the push reads the device back, finds the change in effect, and the bounce goes on to
	/// <see cref="PortDownOutcome.Restored"/>. This is the reconcile path: both the change in the table and the final outcome are asserted.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task CommitLostAfterApplyOnShutdownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		rig.Faults.LoseCommit(1, CommitLoss.AfterApply);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Restored, result);
		Assert.False(result.RequiresOperator, platform.Key);
		Assert.True(platform.Bounce(platform.LongName).SequenceEqual(rig.Log.ConfigLines), $"{platform.Key}: the device received {string.Join(" | ", rig.Log.ConfigLines)}");
		Assert.True(((string[])[$"{platform.LinuxName} down", $"{platform.LinuxName} up"]).SequenceEqual(rig.State.AdminChanges), $"{platform.Key}: the table changed {string.Join(", ", rig.State.AdminChanges)}");
		Assert.Equal(2, rig.Log.CommitAttempts);
		Assert.Equal(2, rig.Log.CommitsExecuted);
		Assert.True(rig.State.Read(platform.LinuxName).LowerUp, platform.Key);
	}

	/// <summary>
	/// The shutdown commits, and the commit of the no-shutdown is lost before the device has seen it: the port is left shut down and the bounce ends as
	/// <see cref="PortDownOutcome.LeftShutdown"/> for an operator, with the state read back as administratively down.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task CommitLostBeforeApplyOnNoShutdownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		rig.Faults.LoseCommit(2, CommitLoss.BeforeApply);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.LeftShutdown, result);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.True(result.RequiresOperator, platform.Key);
		Assert.Equal(PortState.AdminDown, result.FinalState);
		Assert.True(((string[])[$"{platform.LinuxName} down"]).SequenceEqual(rig.State.AdminChanges), $"{platform.Key}: the table changed {string.Join(", ", rig.State.AdminChanges)}");
		Assert.Equal(2, rig.Log.CommitAttempts);
		Assert.Equal(1, rig.Log.CommitsExecuted);
	}

	/// <summary>The commit of the no-shutdown applies and its confirmation is lost: the read-back finds the port up and the bounce ends as <see cref="PortDownOutcome.Restored"/>.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task CommitLostAfterApplyOnNoShutdownAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);
		rig.Faults.LoseCommit(2, CommitLoss.AfterApply);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(platform, run.Completed);
		AssertOutcome(platform, PortDownOutcome.Restored, result);
		Assert.True(((string[])[$"{platform.LinuxName} down", $"{platform.LinuxName} up"]).SequenceEqual(rig.State.AdminChanges), $"{platform.Key}: the table changed {string.Join(", ", rig.State.AdminChanges)}");
		Assert.Equal(2, rig.Log.CommitsExecuted);
		Assert.True(rig.State.Read(platform.LinuxName).LowerUp, platform.Key);
	}

	/// <summary>
	/// Runs a scenario on several platforms at the same time (each on its own device) and fails with the failure of every platform that failed, each named. It lets the scenarios that
	/// wait out a real-time reconcile window cost the longest platform, not the sum.
	/// </summary>
	/// <param name="platforms">The platforms.</param>
	/// <param name="scenario">The scenario.</param>
	/// <returns>A task that completes when every platform has finished.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Each platform's failure is collected so that one report names every vendor that failed.")]
	public static async Task AcrossAsync(IEnumerable<PortPlatformCase> platforms, Func<PortPlatformCase, Task> scenario)
	{
		ArgumentNullException.ThrowIfNull(platforms);
		ArgumentNullException.ThrowIfNull(scenario);

		List<(PortPlatformCase Platform, Task Run)> runs = [.. platforms.Select(platform => (platform, scenario(platform)))];
		List<string> failures = [];
		foreach ((PortPlatformCase platform, Task run) in runs)
		{
			try
			{
				await run;
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				failures.Add($"[{platform.Key}] {ex.Message}");
			}
		}

		Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
	}

	#endregion

	#region Device type

	/// <summary>
	/// A target that names no device type is detected from the device's answer to the detection command, the detected type is the one the later requests and both child pushes
	/// name, and the run goes on as for a named target (a platform that PortDown only diagnoses cannot classify the port, so its run ends as unverifiable).
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task DetectedAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform, PortCondition.Up);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { Target = rig.Target(named: false) }, cancellationToken);

		// Assert
		PortDownResultV2 device = run.Completed;
		PortDownInterfaceResultV2 result = Single(platform, device);
		Assert.True(device.DeviceTypeDetected, platform.Key);
		Assert.Equal(platform.DeviceType, device.DeviceType);
		AssertOutcome(platform, platform.SupportsRemediation ? PortDownOutcome.AlreadyUp : PortDownOutcome.Unverifiable, result);
		AssertNothingConfigured(rig);
	}

	/// <summary>The same detection, followed by a bounce: the child pushes name the detected type, so a credential domain that configures none still works.</summary>
	/// <param name="host">The host.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task DetectedRestoredAsync(WorkflowIntegrationHost host, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		using PortRig rig = PortRig.Create(platform);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.LongName) with { Target = rig.Target(named: false) }, cancellationToken);

		// Assert
		PortDownResultV2 device = run.Completed;
		PortDownInterfaceResultV2 result = Single(platform, device);
		Assert.True(device.DeviceTypeDetected, platform.Key);
		Assert.Equal(platform.DeviceType, device.DeviceType);
		AssertOutcome(platform, PortDownOutcome.Restored, result);
		AssertBounced(rig, platform.LongName);
	}

	/// <summary>
	/// A device type that has no profile ends the device as unsupported, without a connection.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="deviceType">The device type.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the scenario has been asserted.</returns>
	public static async Task UnsupportedAsync(WorkflowIntegrationHost host, string deviceType, CancellationToken cancellationToken)
	{
		// Arrange: a device that would answer, so that nothing in the result can be an accident of an unreachable one.
		using PortRig rig = PortRig.Create(PortPlatformCase.For("cisco_ios"));
		DeviceTargetV2 target = rig.Target() with { DeviceType = deviceType };

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input("GigabitEthernet0/1") with { Target = target }, cancellationToken);

		// Assert
		PortDownResultV2 device = run.Completed;
		Assert.True(device.Unsupported, $"{deviceType}: {device.Outcome} {device.ErrorCode} {device.Error}");
		Assert.Equal(DeviceOutcome.Succeeded, device.Outcome);
		Assert.Empty(device.Interfaces);
		Assert.Equal(0, rig.Server.AcceptedSessions);
	}

	#endregion

	#region Assertions

	internal static string Why(PortPlatformCase platform, PortDownResultV2 device) =>
		$"{platform.Key}: device {device.Outcome} {device.ErrorCode} {device.Error}; {string.Join("; ", device.Interfaces.Select(static item => $"{item.Interface} {item.Outcome} {item.ErrorCode} {item.Error}"))}";

	internal static PortDownInterfaceResultV2 Single(PortPlatformCase platform, PortDownResultV2 device)
	{
		Assert.True(device.Outcome == DeviceOutcome.Succeeded && !device.Unsupported && device.Interfaces.Count == 1, Why(platform, device));
		return device.Interfaces[0];
	}

	internal static void AssertOutcome(PortPlatformCase platform, PortDownOutcome expected, PortDownInterfaceResultV2 actual) =>
		Assert.True(
			actual.Outcome == expected,
			$"{platform.Key}: expected {expected} but the port ended {actual.Outcome} ({actual.InitialState} to {actual.FinalState}, attempts {actual.BounceAttempts}, operator {actual.RequiresOperator}, {actual.ErrorCode}: {actual.Error})");

	/// <summary>Asserts that the device was sent no configuration at all and no commit, and that its table did not change.</summary>
	private static void AssertNothingConfigured(PortRig rig)
	{
		string key = rig.Platform.Key;
		Assert.True(rig.Log.ConfigLines.Count == 0, $"{key}: the device received configuration {string.Join(" | ", rig.Log.ConfigLines)}");
		Assert.True(rig.Platform.EntersWrapperInEverySession || rig.Log.ModeEntries.Count == 0, $"{key}: the device entered configuration mode {string.Join(" | ", rig.Log.ModeEntries)}");
		Assert.True(rig.Log.CommitAttempts == 0, $"{key}: the device received a commit");
		Assert.True(rig.State.AdminChanges.Count == 0, $"{key}: the table changed {string.Join(", ", rig.State.AdminChanges)}");
	}

	/// <summary>
	/// Asserts a completed bounce: the ordered configuration lines are the platform's shutdown lines and then its no-shutdown lines for the name used, a configuration-mode wrapper
	/// was entered for each push (a platform with no configuration mode enters none), a commit-model platform committed twice and others never, and the table went down and up (and the port is up unless <paramref name="expectUp"/> says the fault outlived it).
	/// </summary>
	private static void AssertBounced(PortRig rig, string name, bool expectUp = true)
	{
		PortPlatformCase platform = rig.Platform;
		IReadOnlyList<string> expected = platform.Bounce(name);
		Assert.True(expected.SequenceEqual(rig.Log.ConfigLines), $"{platform.Key}: expected the configuration lines [{string.Join(" | ", expected)}] but the device received [{string.Join(" | ", rig.Log.ConfigLines)}]");
		// RouterOS applies a line when it is entered and has no configuration mode to enter, so no wrapper is seen there.
		Assert.True(platform.Dialect is PortDialect.RouterOs || rig.Log.ModeEntries.Count >= 2, $"{platform.Key}: expected a configuration-mode entry for each push but saw [{string.Join(" | ", rig.Log.ModeEntries)}]");
		Assert.Equal(platform.CommitModel ? 2 : 0, rig.Log.CommitsExecuted);
		Assert.Equal(platform.CommitModel ? 2 : 0, rig.Log.CommitAttempts);
		Assert.True(((string[])[$"{platform.LinuxName} down", $"{platform.LinuxName} up"]).SequenceEqual(rig.State.AdminChanges), $"{platform.Key}: the table changed {string.Join(", ", rig.State.AdminChanges)}");
		InterfaceStatus status = rig.State.Read(platform.LinuxName);
		Assert.True(status.AdminUp, $"{platform.Key}: the port is not administratively up");
		Assert.True(status.LowerUp == expectUp, $"{platform.Key}: the port's carrier is {status.LowerUp}, expected {expectUp}");
	}

	/// <summary>Asserts the secrecy invariant over the history of every instance of the run (the workflow and its child pushes) and over the worker's log.</summary>
	internal static async Task AssertNoSecretsAsync(WorkflowIntegrationHost host, WorkflowRun<PortDownResultV2> run)
	{
		foreach ((WorkflowSnapshot state, WorkflowHistory history) in await host.GetTreeAsync(run.InstanceId))
		{
			SecretScan.AssertClean($"the history of {state.Instance.InstanceId}", history.Json, host.Secrets);
			SecretScan.AssertClean($"the input of {state.Instance.InstanceId}", state.Input, host.Secrets);
			SecretScan.AssertClean($"the output of {state.Instance.InstanceId}", state.Output, host.Secrets);
		}

		SecretScan.AssertClean("the worker log", host.Logs.Text(), host.Secrets);
	}

	#endregion
}
