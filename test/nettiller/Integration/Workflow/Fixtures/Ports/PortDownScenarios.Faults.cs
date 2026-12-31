// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

internal static partial class PortDownScenarios
{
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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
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
		await using PortRig rig = await PortRig.CreateAsync(platform, cancellationToken: cancellationToken);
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
}
