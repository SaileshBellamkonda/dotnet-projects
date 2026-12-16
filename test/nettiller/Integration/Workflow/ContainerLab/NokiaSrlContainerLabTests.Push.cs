// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class NokiaSrlContainerLabTests
{
	#region Configuration push

	/// <summary>
	/// Verifies a committed push against the real router end to end: the line is staged and committed, the verification (a separate session) finds it in the running configuration, the router itself shows it, the
	/// configuration hash changed, a repeat of the same push is skipped by its guard without opening a configuration session, and the removal is committed too. Nothing is saved.
	/// </summary>
	[Fact]
	public async Task Push_WithCommit_CommitsTheChangeASecondSessionSeesAndRemovesItAgain()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-commit";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 set = new([$"set / system information location \"{marker}\""])
		{
			CommitAfter = true,
			Guard = new DeviceConfigGuardV2(SYSTEM_INFORMATION_COMMAND, SkipIfMatches: $@"location\s+{marker}\b"),
			Verify = SystemInformationVerify($@"location\s+{marker}\b"),
			SaveMode = ConfigPushSaveMode.None,
		};
		ConfigChangeV2 remove = new(["delete / system information location"])
		{
			CommitAfter = true,
			Verify = SystemInformationAbsent(@"location\s+\S"),
			SaveMode = ConfigPushSaveMode.None,
		};
		Assert.DoesNotContain(marker, await SrlCli.SystemInformationAsync(lab, cancellationToken), StringComparison.Ordinal);

		// Act
		(WorkflowSnapshot appliedState, ConfigPushResultV2? applied) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, set), cancellationToken);
		string seenByTheRouter = await SrlCli.SystemInformationAsync(lab, cancellationToken);
		(DeviceRunResultV2 secondSession, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2([SYSTEM_INFORMATION_COMMAND]), cancellationToken);
		ConfigPushResultV2 again = await PushAsync(host, target, set, cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, remove, cancellationToken);
		string afterRemoval = await SrlCli.SystemInformationAsync(lab, cancellationToken);

		// Assert
		Assert.NotNull(applied);
		Assert.True(applied!.Outcome == ConfigPushOutcome.Applied, Describe(applied));
		Assert.True(applied.Committed);
		Assert.True(applied.ChangeApplied);
		Assert.False(applied.Saved);
		Assert.False(string.IsNullOrEmpty(applied.BeforeSha256));
		Assert.False(string.IsNullOrEmpty(applied.AfterSha256));
		Assert.NotEqual(applied.BeforeSha256, applied.AfterSha256);
		WorkflowHistory history = (await host.GetHistoryAsync(appliedState.Instance.InstanceId))!;
		Assert.Equal(1, history.Scheduled(SEND_CONFIG));
		Assert.Matches($@"location\s+{marker}\b", seenByTheRouter);
		Assert.Matches($@"location\s+{marker}\b", secondSession.Commands!.Results[0].Output);
		Assert.True(again.Outcome == ConfigPushOutcome.AlreadyApplied, Describe(again));
		Assert.False(again.Committed);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.True(removed.Committed);
		Assert.DoesNotContain(marker, afterRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the rejection path against the real router: a batch whose second <c>set</c> is a parse error ends <c>Failed</c> with the configuration-rejected code and no commit, the first, valid line is not left
	/// in the running configuration, and no staged line survives for the next session. For a platform whose private candidate is discarded when the session leaves configuration
	/// mode the worker reports that the device holds none of the lines it accepted (a retained count of zero), so the result is not <c>PartiallyApplied</c> and no rollback lines are sent (they would only reach a new,
	/// empty candidate, without a commit, and could undo nothing): <c>RollbackAttempted</c> is false. The router holds nothing (asserted below), which is what makes both flags true statements.
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedSet_FailsWithoutACommitAndLeavesNothingBehind()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-rejected";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		ConfigChangeV2 change = new([$"set / system information location \"{marker}\"", "set / bogus-path foo"])
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			RollbackCommands = ["delete / system information location"],
		};

		// Act
		ConfigPushResultV2 result = await PushAsync(host, Target(lab), change, cancellationToken);
		string running = await SrlCli.SystemInformationAsync(lab, cancellationToken);
		string candidates = await SrlCli.CandidatesAsync(lab, cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.Committed);
		Assert.False(result.ChangeApplied);
		Assert.False(result.PartiallyApplied, Describe(result));
		Assert.False(result.RollbackAttempted, Describe(result));
		Assert.DoesNotContain(marker, running, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the other rejection path against the real router: every line parses but the device refuses the COMMIT (<c>Error: Commit failed</c>, a reference to a subinterface that does not exist). The push ends
	/// <c>Failed</c> with the configuration-rejected code, nothing is committed, and the driver discarded the candidate the device kept. As in the rejected-set test the worker reports that the device holds none of the
	/// lines it staged (a retained count of zero, on a private-candidate platform), so the result is not partially applied, which matches what the router holds (asserted below).
	/// </summary>
	[Fact]
	public async Task Push_WithACommitTheDeviceRefuses_FailsAndDiscardsTheCandidate()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		ConfigChangeV2 change = new(["set / network-instance default interface ethernet-1/1.0"])
		{
			CommitAfter = true,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
		};

		// Act
		ConfigPushResultV2 result = await PushAsync(host, Target(lab), change, cancellationToken);
		string candidates = await SrlCli.CandidatesAsync(lab, cancellationToken);
		string running = await SrlCli.RunAsync(lab, "info from running / network-instance default", cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.Committed);
		Assert.False(result.ChangeApplied);
		Assert.False(result.PartiallyApplied, Describe(result));
		Assert.False(result.RollbackAttempted, Describe(result));
		Assert.DoesNotContain("ethernet-1/1.0", running, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies what the driver promises about uncommitted lines against the real device, which keeps a private candidate across SSH sessions: lines staged in a session that ends without a commit are DISCARDED by the
	/// driver when the session closes, so the next session finds an empty candidate and nothing reaches the running configuration. The same session sees its staged line (the control that proves the check can fail).
	/// </summary>
	[Fact]
	public async Task RunCommands_WithAnUncommittedStagedChange_DiscardsItWhenTheSessionEnds()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-staged";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);

		// Act
		(DeviceRunResultV2 staging, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2(["enter candidate private", $"set / system information contact {marker}", "diff"]), cancellationToken);
		string diffAfterwards = await SrlCli.CandidateDiffAsync(lab, cancellationToken);
		(DeviceRunResultV2 next, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2(["enter candidate private", "diff"]), cancellationToken);
		string running = await SrlCli.SystemInformationAsync(lab, cancellationToken);

		// Assert
		Assert.Contains(marker, staging.Commands!.Results[2].Output, StringComparison.Ordinal);
		Assert.True(string.IsNullOrWhiteSpace(diffAfterwards), $"The candidate still holds staged lines after the session that staged them ended:\n{diffAfterwards}");
		Assert.DoesNotContain("is not empty", next.Commands!.Results[0].Output, StringComparison.Ordinal);
		Assert.DoesNotContain(marker, next.Commands.Results[1].Output, StringComparison.Ordinal);
		Assert.DoesNotContain(marker, running, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the other half of the promise against the real device: lines another operator left staged in the private candidate of the account (it outlives their session) are not NetTiller's. The driver stages in
	/// a candidate of its own, so the commit of a new push commits only the push's own line, and the other operator's lines stay where they were, uncommitted.
	/// </summary>
	[Fact]
	public async Task Push_WithStaleLinesLeftInTheSharedCandidate_LeavesThemAndCommitsOnlyItsOwnLine()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string stale = "nt-it-stale";
		const string own = "nt-it-entry";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 change = new([$"set / system information location \"{own}\""])
		{
			CommitAfter = true,
			Verify = SystemInformationVerify($@"location\s+{own}\b"),
			SaveMode = ConfigPushSaveMode.None,
		};
		_ = await SrlCli.StageAsync(lab, [$"set / system information contact {stale}"], cancellationToken);
		string control = await SrlCli.CandidateDiffAsync(lab, cancellationToken);

		// Act
		ConfigPushResultV2 result = await PushAsync(host, target, change, cancellationToken);
		string running = await SrlCli.SystemInformationAsync(lab, cancellationToken);
		string staged = await SrlCli.CandidateDiffAsync(lab, cancellationToken);
		string candidates = await SrlCli.CandidatesAsync(lab, cancellationToken);
		_ = await SrlCli.DiscardAsync(lab, cancellationToken);

		// Remove the push's own line again.
		ConfigPushResultV2 removed = await PushAsync(host, target, new ConfigChangeV2(["delete / system information location"]) { CommitAfter = true, SaveMode = ConfigPushSaveMode.None }, cancellationToken);

		// Assert
		Assert.Contains(stale, control, StringComparison.Ordinal);
		Assert.True(result.Outcome == ConfigPushOutcome.Applied, Describe(result));
		Assert.Matches($@"location\s+{own}\b", running);
		Assert.DoesNotContain(stale, running, StringComparison.Ordinal);
		Assert.Contains(stale, staged, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
	}

	/// <summary>
	/// Verifies <c>SaveMode.Save</c> against the real router: the push reports itself saved (the driver requires the device's own <c>Saved current running configuration</c> reply to <c>save startup</c>), and the
	/// startup configuration file on the router really contains the change. The removal is committed and saved too.
	/// </summary>
	[Fact]
	public async Task Push_WithSaveModeSave_WritesTheChangeToTheStartupConfiguration()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-save";
		const string startupFile = "/etc/opt/srlinux/config.json";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 set = new([$"set / system information location \"{marker}\""])
		{
			CommitAfter = true,
			Verify = SystemInformationVerify($@"location\s+{marker}\b"),
			SaveMode = ConfigPushSaveMode.Save,
		};
		ConfigChangeV2 remove = new(["delete / system information location"])
		{
			CommitAfter = true,
			Verify = SystemInformationAbsent(@"location\s+\S"),
			SaveMode = ConfigPushSaveMode.Save,
		};

		// Act
		ConfigPushResultV2 saved = await PushAsync(host, target, set, cancellationToken);
		ContainerLabExecResult inStartup = await lab.ExecAsync(NokiaSrlLab.SRL_NODE, $"sh -c \"grep -o {marker} {startupFile} || echo absent\"", cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, remove, cancellationToken);
		ContainerLabExecResult afterRemoval = await lab.ExecAsync(NokiaSrlLab.SRL_NODE, $"sh -c \"grep -o {marker} {startupFile} || echo absent\"", cancellationToken);

		// Assert
		Assert.True(saved.Outcome == ConfigPushOutcome.Applied, Describe(saved));
		Assert.True(saved.Saved);
		Assert.Equal(marker, inStartup.Stdout.Trim());
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.True(removed.Saved);
		Assert.Equal("absent", afterRemoval.Stdout.Trim());
	}

	#endregion
}
