// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class VyosContainerLabTests
{
	/// <summary>
	/// The candidate of a CLI session is private to it: session A stages a line and stays open; session B (another client) commits meanwhile and commits nothing of A's; once A is gone the line is gone
	/// too. B commits while A is still connected, so this proves the device keeps the candidate private, not merely that NetTiller discards it when it leaves.
	/// </summary>
	[Fact]
	public async Task PrivateCandidate_DroppedOnDisconnect()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode nodeA = VyosNode.Create(lab);
		using VyosNode nodeB = VyosNode.Create(lab);
		const string descriptionA = "nt-private-a";
		const string descriptionB = "nt-private-b";

		try
		{
			(string compareInA, string emptyCommit, ConfigResult commitInB, string runningDuring) = await nodeA.Client.ExecuteAsync(
				nodeA.Target,
				async (session, token) =>
				{
					_ = await session.SendConfigAsync([$"set {LOOPBACK_DESCRIPTION} {descriptionA}"], null, token);

					// Session B, meanwhile: first a commit with nothing staged (a raw session; NetTiller refuses a commit-only call on a private-candidate platform), then a commit of a line of its own.
					string empty = await nodeB.Client.ExecuteAsync(nodeB.Target, (sessionB, tokenB) => sessionB.CommitAsync(null, tokenB), token);
					ConfigResult commit = await nodeB.Client.SendConfigAsync(nodeB.Target, [$"set {LOOPBACK_DESCRIPTION} {descriptionB}"], new ConfigOptions { CommitAfter = true }, token);
					string running = await nodeB.ReadRunningCommandsAsync(token);
					CommandResult compare = await session.SendCommandAsync("compare", null, token);
					return (compare.Output, empty, commit, running);
				},
				cancellationToken);

			Note($"Session B's commit with nothing staged printed: {emptyCommit.Replace("\r", string.Empty, StringComparison.Ordinal).Trim()}");
			Note($"Session A's compare after B's commit: {compareInA.Replace("\r", string.Empty, StringComparison.Ordinal).Trim()}");

			// A staged its line and stayed connected; B committed its own: the running configuration holds B's line and nothing of A's, and A still holds its own staged line.
			Assert.DoesNotContain(descriptionA, emptyCommit, StringComparison.Ordinal);
			Assert.True(commitInB.Committed);
			Assert.DoesNotContain(descriptionA, commitInB.Output, StringComparison.Ordinal);
			Assert.Contains(descriptionB, runningDuring, StringComparison.Ordinal);
			Assert.DoesNotContain(descriptionA, runningDuring, StringComparison.Ordinal);
			Assert.Contains(descriptionA, compareInA, StringComparison.Ordinal);

			// Session A is gone: its staged line did not survive it, and B's commit is still the running state.
			string runningAfter = await nodeB.ReadRunningCommandsAsync(cancellationToken);
			Assert.DoesNotContain(descriptionA, runningAfter, StringComparison.Ordinal);
			Assert.Contains(descriptionB, runningAfter, StringComparison.Ordinal);
		}
		finally
		{
			await nodeB.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// A commit whose reply never comes in time (a post-commit hook holds the prompt for 30 s after the commit is applied): the Core client raises <see cref="DeviceCommitOutcomeUnknownException"/>; the
	/// push workflow's apply step fails with <c>CommitOutcomeUnknown</c>, the workflow reads the device back, finds the change and ends <see cref="ConfigPushOutcome.Applied"/>.
	/// </summary>
	[Fact]
	public async Task CommitOutcomeUnknown_Reconciles()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string firstDescription = "nt-unknown-core";
		const string secondDescription = "nt-unknown-o6";

		try
		{
			await node.InstallHookAsync(VyosNode.POST_HOOK_DIRECTORY, sleepSeconds: 30, cancellationToken);

			// The Core client: the 5 s the caller allows pass, the session is dropped, and the outcome is unknown (the hook runs after the commit was applied, so it did land).
			Stopwatch stopwatch = Stopwatch.StartNew();
			DeviceCommitOutcomeUnknownException unknown = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
				() => node.Client.SendConfigAsync(node.Target, [$"set {LOOPBACK_DESCRIPTION} {firstDescription}"], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(5) }, cancellationToken));
			Note($"Core client: DeviceCommitOutcomeUnknownException after {stopwatch.Elapsed.TotalSeconds:F1} s (CommitConfirmed={unknown.CommitConfirmed}).");
			Assert.False(unknown.CommitConfirmed);
			Assert.Contains(firstDescription, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);

			// The workflow: the same condition through the step.
			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {secondDescription}"])
				{
					CommitAfter = true,
					CommitTimeout = TimeSpan.FromSeconds(5),
					SaveMode = ConfigPushSaveMode.None,
					CommitReconcileTimeout = TimeSpan.FromSeconds(120),
					Verify = new ConfigVerifyV2(["show configuration commands"], [$"{LOOPBACK_DESCRIPTION} '{secondDescription}'"]) { Timeout = TimeSpan.FromSeconds(30), Interval = TimeSpan.FromSeconds(3), MaxInterval = TimeSpan.FromSeconds(6) },
				});

			stopwatch.Restart();
			WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input);
			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.WaitAsync<ConfigPushResultV2>(instance, _patient, cancellationToken);
			Note($"O6 push with an unconfirmed commit took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.Applied, result!.Outcome);
			Assert.True(result.CommitReconciled);
			Assert.True(result.ChangeApplied);
			Assert.True(result.Committed);
			Assert.NotEqual(result.BeforeSha256, result.AfterSha256);

			// The step-level fact: the apply step failed with CommitOutcomeUnknown (the workflow then read the device back).
			WorkflowHistory history = (await host.GetTreeAsync(instance.InstanceId, TestContext.Current.CancellationToken))[0].History;
			Assert.Contains(history.Entries, entry => entry.Type == WorkflowHistory.TASK_FAILED && entry.Reason?.Contains(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, StringComparison.Ordinal) == true);
			Assert.Contains(secondDescription, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
		}
		finally
		{
			await node.RemoveHookAsync();
			await node.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// The other side of the same timeout: a slow PRE-commit hook. The commit has not been applied when the client gives up, the session is dropped, and VyOS aborts a commit that is still running when its
	/// SSH connection ends, so the change never lands. The workflow reads the device back until its window ends and reports <see cref="ConfigPushOutcome.NotApplied"/>, not <see cref="ConfigPushOutcome.Applied"/>.
	/// </summary>
	[Fact]
	public async Task CommitOutcomeUnknown_PreHookCutOff_ReconcilesToNotApplied()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-prehook-cut";

		try
		{
			await node.InstallHookAsync(VyosNode.PRE_HOOK_DIRECTORY, sleepSeconds: 120, cancellationToken);
			ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {description}"])
				{
					CommitAfter = true,
					CommitTimeout = TimeSpan.FromSeconds(5),
					SaveMode = ConfigPushSaveMode.None,
					CommitReconcileTimeout = TimeSpan.FromSeconds(25),
					Verify = new ConfigVerifyV2(["show configuration commands"], [$"{LOOPBACK_DESCRIPTION} '{description}'"]) { Timeout = TimeSpan.FromSeconds(20), Interval = TimeSpan.FromSeconds(4), MaxInterval = TimeSpan.FromSeconds(6) },
				});

			Stopwatch stopwatch = Stopwatch.StartNew();
			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input, cancellationToken);
			Note($"O6 push whose pre-commit hook outlived the client took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.NotApplied, result!.Outcome);
			Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
			Assert.True(result.CommitReconciled);
			Assert.False(result.ChangeApplied);

			// Long after the client gave up the commit is still not there: it was cut off with the session, not merely slow.
			ConfigSnapshot after = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
			Assert.Equal(before.Sha256, after.Sha256);
			Assert.DoesNotContain(description, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
		}
		finally
		{
			await node.RemoveHookAsync();
			await node.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// A push whose verification never passes is rolled back: the rollback commands are committed and the running configuration afterwards is the one from before the push (same hash).
	/// </summary>
	[Fact]
	public async Task CommitPush_VerifyFails_RollsBack()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-verify-fails";

		try
		{
			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {description}"])
				{
					CommitAfter = true,
					SaveMode = ConfigPushSaveMode.None,
					RollbackCommands = [$"delete {LOOPBACK_DESCRIPTION}"],
					Verify = new ConfigVerifyV2(["show configuration commands"], ["this text is never in the configuration"]) { Timeout = TimeSpan.FromSeconds(6), Interval = TimeSpan.FromSeconds(3), MaxInterval = TimeSpan.FromSeconds(3) },
				});

			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input, cancellationToken);

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.RolledBack, result!.Outcome);
			Assert.True(result.RollbackAttempted);
			Assert.True(result.VerifyAttempts >= 1);
			Assert.NotNull(result.BeforeSha256);
			Assert.Equal(result.BeforeSha256, result.AfterSha256);

			// The device itself agrees: the change is gone from the running configuration.
			Assert.DoesNotContain(description, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
			ConfigBackupResultV2 backup = await BackupAsync(host, lab, includeText: false, previousSha256: null, cancellationToken);
			Assert.Equal(result.BeforeSha256, backup.Sha256);
		}
		finally
		{
			await node.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}
}
