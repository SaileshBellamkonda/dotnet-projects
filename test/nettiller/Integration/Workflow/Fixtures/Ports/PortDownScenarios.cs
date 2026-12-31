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
internal static partial class PortDownScenarios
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
		await using PortRig rig = await PortRig.CreateAsync(platform, PortCondition.Up, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, PortCondition.Up, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, PortCondition.AdminDown, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, PortCondition.ErrDisabled, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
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
		await using PortRig rig = await PortRig.CreateAsync(platform, PortCondition.Up, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);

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
		await using PortRig rig = await PortRig.CreateAsync(PortPlatformCase.For("cisco_ios"), cancellationToken: cancellationToken);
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
