// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The rows of the hybrid PortDown suite: the scenarios of <see cref="PortDownScenarios"/> that gain from a real kernel behind the vendor CLI, run against a <see cref="KernelPortRig"/>. Each row
/// runs the real workflow, steps and drivers over real SSH to the in-process scripted device, and asserts the outcome <em>and the final status of both ends of the link as the kernel
/// reports it</em>, read by an independent command, not the workflow's account of what it did.
/// </summary>
/// <remarks>
/// <para>
/// The remote fault is real. A port is operationally down because its peer end, on the other node, is administratively down; a bounce cannot clear that, so a row that expects the port to recover
/// brings the peer up itself, on an event (<see cref="KernelPortRig.BringPeerUpWhenThePortIsEnabledAsync"/>: the no-shutdown has reached the kernel; or the workflow's hold-down timer in its
/// history), and a row that expects a flap takes it down again on the stabilization timer. Nothing sleeps and nothing counts status reads.
/// </para>
/// <para>
/// The honest limit: the vendor text is ours (see <see cref="PortStatusRenderer"/>), except the Linux host, whose status is what the kernel's own <c>ip link show</c> printed (BusyBox). A veth
/// flips its carrier instantly, so these rows say nothing about link-negotiation timing, and no traffic crosses the link.
/// </para>
/// </remarks>
internal static class KernelPortScenarios
{
	/// <summary>
	/// The hold-down and the stabilization period of the rows that act on the lab while the workflow waits: long enough for the test to see the timer and then run a command on the peer node, which
	/// took up to eight seconds in the worst run measured (every class of the suite at once, on a machine with a load average of twenty on eight cores) and half a second on a quiet box.
	/// </summary>
	private static readonly TimeSpan _watchedPeriod = TimeSpan.FromSeconds(10);

	/// <summary>The recovery window of the row where the port stays down: it is waited out in full, twice.</summary>
	private static readonly TimeSpan _stillDownWindow = TimeSpan.FromSeconds(3);

	private static readonly InterfaceStatus _up = new(Exists: true, AdminUp: true, LowerUp: true);

	private static readonly InterfaceStatus _noCarrier = new(Exists: true, AdminUp: true, LowerUp: false);

	private static readonly InterfaceStatus _adminDown = new(Exists: true, AdminUp: false, LowerUp: false);

	/// <summary>A port that is up, with its peer up, ends as <see cref="PortDownOutcome.AlreadyUp"/>; nothing is configured and the kernel shows both ends up.</summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task AlreadyUpAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, PortCondition.Up, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run, out PortDownResultV2 device);
		AssertOutcome(rig, PortDownOutcome.AlreadyUp, result);
		Assert.Equal(PortState.Up, result.InitialState);
		Assert.Equal(PortState.Up, result.FinalState);
		Assert.Equal(platform.ReportsDeviceName ? rig.PortName : null, result.DeviceInterface);
		Assert.Equal(platform.DeviceType, device.DeviceType);
		Assert.False(device.DeviceTypeDetected, platform.Key);
		AssertNothingConfigured(rig);
		await AssertKernelAsync(rig, _up, _up, cancellationToken);
	}

	/// <summary>A port somebody shut down ends as <see cref="PortDownOutcome.SkippedAdminDown"/> and is left as found: the kernel still shows it administratively down.</summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task SkippedAdminDownAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, PortCondition.AdminDown, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(), cancellationToken);

		// Assert: the peer is up, and has no carrier because the device's end is down.
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.SkippedAdminDown, result);
		Assert.Equal(PortState.AdminDown, result.InitialState);
		Assert.False(result.RequiresOperator, platform.Key);
		AssertNothingConfigured(rig);
		await AssertKernelAsync(rig, _adminDown, _noCarrier, cancellationToken);
	}

	/// <summary>
	/// With diagnosis only, a port that is genuinely down (its peer is) ends as <see cref="PortDownOutcome.Diagnosed"/> and the catalog's diagnostic commands ran, each for the port, in order; the
	/// kernel is unchanged. On the Linux host the status command is answered by the kernel's own <c>ip link show</c>.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task DiagnosedAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input() with { Actions = PortDownActions.Diagnose }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.Diagnosed, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		IReadOnlyList<DeviceCommandResultV2> diagnostics = result.Diagnostics ?? throw new Xunit.Sdk.XunitException($"{platform.Key}: no diagnostics.");
		Assert.True(
			platform.Diagnostics(rig.PortName).SequenceEqual(diagnostics.Select(static diagnostic => diagnostic.Command)),
			$"{platform.Key}: the diagnostics ran {string.Join(" | ", diagnostics.Select(static diagnostic => diagnostic.Command))}");
		foreach (DeviceCommandResultV2 diagnostic in diagnostics)
		{
			Assert.True(diagnostic.IsSuccess(), $"{platform.Key}: {diagnostic.Command} failed with {diagnostic.ErrorCode}.");
			string output = diagnostic.Output ?? string.Empty;
			Assert.True(
				output.Contains(PortStatusRenderer.DIAGNOSTIC_MARKER, StringComparison.Ordinal) || output.Contains(rig.PortName, StringComparison.Ordinal),
				$"{platform.Key}: {diagnostic.Command} was not answered from the table: {output}");
		}

		AssertNothingConfigured(rig);
		await AssertKernelAsync(rig, _noCarrier, _adminDown, cancellationToken);
		await PortDownScenarios.AssertNoSecretsAsync(host, run);
	}

	/// <summary>
	/// The peer stays down, so the bounce cannot restore the port: the run ends as <see cref="PortDownOutcome.StillDown"/> after the one attempt it was given. The device was told to take the port
	/// down and up again (the kernel was written twice) and the kernel shows it administratively up with no carrier.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task StillDownAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input() with { RecoveryTimeout = _stillDownWindow }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.StillDown, result);
		Assert.Equal(1, result.BounceAttempts);
		Assert.Equal(PortState.OperDown, result.FinalState);
		AssertBounced(rig);
		await AssertKernelAsync(rig, _noCarrier, _adminDown, cancellationToken);
	}

	/// <summary>
	/// The remote fault clears while the workflow recovers (the test brings the peer end up when the no-shutdown has reached the kernel): the port is bounced and ends as
	/// <see cref="PortDownOutcome.Restored"/>. The device received the platform's shutdown lines then its no-shutdown lines (a commit-model platform committed each, and the commit is what ran
	/// <c>ip link set</c>), and the kernel shows both ends up. The secrecy invariant holds over the history of every instance of the run and over the worker's log.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task RestoredAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, cancellationToken: cancellationToken);

		// Act
		WorkflowInstanceId instance = await host.StartPortDownAsync(rig.Input());
		Task<WorkflowRun<PortDownResultV2>> finished = host.WaitPortDownAsync(instance, cancellationToken);
		await rig.BringPeerUpWhenThePortIsEnabledAsync(finished, cancellationToken);
		WorkflowRun<PortDownResultV2> run = await finished;

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.Restored, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		Assert.Equal(PortState.Up, result.FinalState);
		Assert.Equal(1, result.BounceAttempts);
		Assert.False(result.RequiresOperator, platform.Key);
		AssertBounced(rig);
		await AssertKernelAsync(rig, _up, _up, cancellationToken);
		await PortDownScenarios.AssertNoSecretsAsync(host, run);
	}

	/// <summary>
	/// The port comes up after the bounce and drops again while the workflow waits out the stabilization period (the test takes the peer end down again when the history shows that timer): the run
	/// ends as <see cref="PortDownOutcome.Flapping"/> and the kernel shows the device's end administratively up with no carrier.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task FlappingAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange: no hold-down and no bounce delay, and a peer that comes up as soon as the port is enabled, so the first timer of the workflow is the stabilization period.
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, cancellationToken: cancellationToken);
		PortDownInputV2 input = rig.Input() with { StabilizationPeriod = _watchedPeriod };

		// Act
		WorkflowInstanceId instance = await host.StartPortDownAsync(input);
		Task<WorkflowRun<PortDownResultV2>> finished = host.WaitPortDownAsync(instance, cancellationToken);
		await rig.BringPeerUpWhenThePortIsEnabledAsync(finished, cancellationToken);
		await host.WaitForTimerAsync(instance, 1, platform.Key, cancellationToken);
		await rig.Link.SetPeerAdminAsync(up: false, cancellationToken);
		WorkflowRun<PortDownResultV2> run = await finished;

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.Flapping, result);
		Assert.Equal(1, result.BounceAttempts);
		Assert.Equal(PortState.OperDown, result.FinalState);
		AssertBounced(rig);
		await AssertKernelAsync(rig, _noCarrier, _adminDown, cancellationToken);
	}

	/// <summary>
	/// The port comes back on its own while the workflow waits out the hold-down (the test brings the peer end up when the history shows that timer): the run ends as
	/// <see cref="PortDownOutcome.RecoveredWithoutAction"/>, the device is sent nothing, and the kernel shows both ends up and was never written.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task RecoveredWithoutActionAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, cancellationToken: cancellationToken);
		PortDownInputV2 input = rig.Input() with { HoldDown = _watchedPeriod };

		// Act
		WorkflowInstanceId instance = await host.StartPortDownAsync(input);
		await host.WaitForTimerAsync(instance, 1, platform.Key, cancellationToken);
		await rig.Link.SetPeerAdminAsync(up: true, cancellationToken);
		WorkflowRun<PortDownResultV2> run = await host.WaitPortDownAsync(instance, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.RecoveredWithoutAction, result);
		Assert.Equal(PortState.OperDown, result.InitialState);
		Assert.Equal(PortState.Up, result.FinalState);
		AssertNothingConfigured(rig);
		await AssertKernelAsync(rig, _up, _up, cancellationToken);
	}

	/// <summary>
	/// A port the kernel does not have ends as <see cref="PortDownOutcome.NotFound"/> and nothing is configured. On the Linux host the text that says so is the kernel's own (BusyBox:
	/// <c>ip: can't find device 'eth99'</c>), which is what the profile's not-found patterns must recognise.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task NotFoundAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, PortCondition.Up, cancellationToken: cancellationToken);

		// Act
		WorkflowRun<PortDownResultV2> run = await host.RunPortDownAsync(rig.Input(platform.MissingName), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.NotFound, result);
		Assert.Equal(PortState.NotFound, result.InitialState);
		AssertNothingConfigured(rig);
		Assert.Equal(InterfaceStatus.Missing, await rig.Link.ReadAsync(rig.Link.DeviceNode, platform.MissingName, cancellationToken));
		await AssertKernelAsync(rig, _up, _up, cancellationToken);
	}

	/// <summary>
	/// The shutdown commits and the connection drops before the device confirms it: the push reads the device back, finds the change in effect (the kernel was written by the commit), and the bounce
	/// goes on to <see cref="PortDownOutcome.Restored"/> once the test brings the peer up. This is the reconcile path against a real kernel: the read-back sees the real administrative state.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="lab">The kernel lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the row has been asserted.</returns>
	public static async Task CommitLostAfterApplyOnShutdownAsync(WorkflowIntegrationHost host, KernelLab lab, PortPlatformCase platform, CancellationToken cancellationToken)
	{
		// Arrange
		await using KernelPortRig rig = await KernelPortRig.CreateAsync(lab, platform, cancellationToken: cancellationToken);
		rig.Faults.LoseCommit(1, CommitLoss.AfterApply);

		// Act
		WorkflowInstanceId instance = await host.StartPortDownAsync(rig.Input());
		Task<WorkflowRun<PortDownResultV2>> finished = host.WaitPortDownAsync(instance, cancellationToken);
		await rig.BringPeerUpWhenThePortIsEnabledAsync(finished, cancellationToken);
		WorkflowRun<PortDownResultV2> run = await finished;

		// Assert
		PortDownInterfaceResultV2 result = Single(rig, run);
		AssertOutcome(rig, PortDownOutcome.Restored, result);
		Assert.False(result.RequiresOperator, platform.Key);
		AssertBounced(rig);
		await AssertKernelAsync(rig, _up, _up, cancellationToken);
	}

	/// <summary>Asserts that the device was sent no configuration and no commit, and that the kernel was never written through it.</summary>
	private static void AssertNothingConfigured(KernelPortRig rig)
	{
		string key = rig.Platform.Key;
		Assert.True(rig.Log.ConfigLines.Count == 0, $"{key}: the device received configuration {string.Join(" | ", rig.Log.ConfigLines)}");
		Assert.True(rig.Platform.EntersWrapperInEverySession || rig.Log.ModeEntries.Count == 0, $"{key}: the device entered configuration mode {string.Join(" | ", rig.Log.ModeEntries)}");
		Assert.True(rig.Log.CommitAttempts == 0, $"{key}: the device received a commit");
		Assert.True(rig.State.AdminWrites.Count == 0, $"{key}: the kernel was written {string.Join(", ", rig.State.AdminWrites)}");
	}

	/// <summary>
	/// Asserts a completed bounce: the ordered configuration lines are the platform's shutdown lines and then its no-shutdown lines for the port, a configuration-mode wrapper was entered for each push,
	/// a commit-model platform committed twice and others never, and the kernel was written down and then up.
	/// </summary>
	private static void AssertBounced(KernelPortRig rig)
	{
		PortPlatformCase platform = rig.Platform;
		IReadOnlyList<string> expected = platform.Bounce(rig.PortName);
		Assert.True(expected.SequenceEqual(rig.Log.ConfigLines), $"{platform.Key}: expected the configuration lines [{string.Join(" | ", expected)}] but the device received [{string.Join(" | ", rig.Log.ConfigLines)}]");
		Assert.True(rig.Log.ModeEntries.Count >= 2, $"{platform.Key}: expected a configuration-mode entry for each push but saw [{string.Join(" | ", rig.Log.ModeEntries)}]");
		Assert.Equal(platform.CommitModel ? 2 : 0, rig.Log.CommitsExecuted);
		Assert.Equal(platform.CommitModel ? 2 : 0, rig.Log.CommitAttempts);
		string name = rig.Link.DeviceInterface;
		Assert.True(((string[])[$"{name} down", $"{name} up"]).SequenceEqual(rig.State.AdminWrites), $"{platform.Key}: the kernel was written {string.Join(", ", rig.State.AdminWrites)}");
	}

	/// <summary>Asserts what the kernel shows for both ends of the link at the end of the row, read by an independent command.</summary>
	private static async Task AssertKernelAsync(KernelPortRig rig, InterfaceStatus device, InterfaceStatus peer, CancellationToken cancellationToken)
	{
		InterfaceStatus actualDevice = await rig.ReadDeviceAsync(cancellationToken);
		InterfaceStatus actualPeer = await rig.ReadPeerAsync(cancellationToken);
		Assert.True(actualDevice == device, $"{rig.Platform.Key}: the kernel shows {rig.Link.DeviceNode}:{rig.Link.DeviceInterface} as {actualDevice}, expected {device}");
		Assert.True(actualPeer == peer, $"{rig.Platform.Key}: the kernel shows {rig.Link.PeerNode}:{rig.Link.PeerInterface} as {actualPeer}, expected {peer}");
		AssertNoServerErrors(rig);
	}

	/// <summary>
	/// Asserts that the scripted device recorded no server-side error. A command of the lab that fails or times out inside the interface state is thrown on the shell's pump thread, and the server records
	/// it there: all the workflow sees is a device that stopped answering, so a row checks this first, and a broken lab is reported as a broken lab and not as a wrong outcome.
	/// </summary>
	private static void AssertNoServerErrors(KernelPortRig rig) =>
		Assert.True(rig.Server.Errors.Count == 0, $"{rig.Platform.Key}: the scripted device recorded errors (a command of the lab failed or timed out): {string.Join(" | ", rig.Server.Errors)}");

	/// <summary>Reads the one interface result of a finished run, after checking that the device recorded no error.</summary>
	private static PortDownInterfaceResultV2 Single(KernelPortRig rig, WorkflowRun<PortDownResultV2> run) => Single(rig, run, out _);

	private static PortDownInterfaceResultV2 Single(KernelPortRig rig, WorkflowRun<PortDownResultV2> run, out PortDownResultV2 device)
	{
		AssertNoServerErrors(rig);
		device = run.Completed;
		return PortDownScenarios.Single(rig.Platform, device);
	}

	private static void AssertOutcome(KernelPortRig rig, PortDownOutcome expected, PortDownInterfaceResultV2 actual)
	{
		AssertNoServerErrors(rig);
		PortDownScenarios.AssertOutcome(rig.Platform, expected, actual);
	}
}
