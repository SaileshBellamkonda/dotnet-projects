// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class FrrContainerLabTests
{
	#region Configuration push

	/// <summary>
	/// Verifies a push against the real router end to end: an interface description is configured and verified in <c>show running-config</c>, the router itself shows it, the configuration hash changed, a repeat
	/// guarded by the description is skipped without opening a configuration session, the same lines pushed again WITHOUT the guard are accepted (the router answers the second <c>interface</c> line with a
	/// <c>% Configuration applied with notes</c> line that is not an error), and the removal is verified.
	/// </summary>
	[Fact]
	public async Task Push_OfAnInterfaceDescription_AppliesVerifiesAcceptsTheNotesLineAndRemovesIt()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-description";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 guarded = DescribePort(port, text) with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: $@"^ description {text}$") };
		Assert.DoesNotContain(text, await FrrVtysh.RunningConfigAsync(lab, cancellationToken), StringComparison.Ordinal);

		// Act
		(WorkflowSnapshot appliedState, ConfigPushResultV2? applied) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, guarded), cancellationToken);
		string seenByTheRouter = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);
		ConfigPushResultV2 skipped = await PushAsync(host, target, guarded, cancellationToken);
		ConfigPushResultV2 again = await PushAsync(host, target, DescribePort(port, text), cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port), cancellationToken);
		string afterRemoval = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);

		// Assert
		Assert.NotNull(applied);
		Assert.True(applied!.Outcome == ConfigPushOutcome.Applied, Describe(applied));
		Assert.True(applied.ChangeApplied);
		Assert.False(applied.Committed);
		Assert.False(applied.Saved);
		Assert.False(string.IsNullOrEmpty(applied.BeforeSha256));
		Assert.False(string.IsNullOrEmpty(applied.AfterSha256));
		Assert.NotEqual(applied.BeforeSha256, applied.AfterSha256);
		WorkflowHistory history = (await host.GetHistoryAsync(appliedState.Instance.InstanceId))!;
		Assert.Equal(1, history.Scheduled(SEND_CONFIG));
		Assert.Matches($@"(?m)^interface {Port(port)}\r?\n description {text}\r?\n", seenByTheRouter);
		Assert.True(skipped.Outcome == ConfigPushOutcome.AlreadyApplied, Describe(skipped));
		Assert.True(again.Outcome == ConfigPushOutcome.Applied, Describe(again));
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.DoesNotContain(text, afterRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the rollback path against the real router: the first line of the change is valid and applied at once (FRR has no candidate), the second is rejected as <c>% Unknown command</c>; the push ends
	/// <c>RolledBack</c> with the configuration-rejected code, the rollback commands removed the valid line, and the session was left in privileged mode (the next command reports the plain prompt).
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedLine_RollsTheAppliedLineBackAndLeavesConfigurationMode()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-rollback";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 change = new([$"interface {Port(port)}", $"description {text}", "bogus-thing"])
		{
			SaveMode = ConfigPushSaveMode.None,
			RollbackCommands = [$"interface {Port(port)}", "no description"],
		};

		// Act
		ConfigPushResultV2 result = await PushAsync(host, target, change, cancellationToken);
		string running = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);
		(DeviceRunResultV2 next, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2(["show interface eth2"]), cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.RolledBack, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.DoesNotContain(text, running, StringComparison.Ordinal);
		Assert.Equal($"{FrrLab.FRR_NODE}#", next.Commands!.Results[0].Prompt);
	}

	/// <summary>
	/// Verifies what a rejected line leaves behind when the change has no rollback commands: the push ends <c>Failed</c> with the configuration-rejected code and says it is PARTIALLY applied, and the router
	/// really does hold the valid first line (the description), which a following push then removes.
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedLineAndNoRollback_ReportsAPartialApplyThatIsReallyOnTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-partial";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 change = new([$"interface {Port(port)}", $"description {text}", "bogus-thing"]) { SaveMode = ConfigPushSaveMode.None };

		// Act
		ConfigPushResultV2 result = await PushAsync(host, target, change, cancellationToken);
		string running = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port), cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.True(result.PartiallyApplied);
		Assert.False(result.RollbackAttempted);
		Assert.Contains($"description {text}", running, StringComparison.Ordinal);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
	}

	/// <summary>
	/// Verifies <c>SaveMode.Save</c> against the real router: the push reports itself saved (<c>write memory</c> answered), and the configuration files <c>write memory</c> writes (one per daemon, under
	/// <c>/etc/frr</c>) really contain the change. The removal is saved too.
	/// </summary>
	[Fact]
	public async Task Push_WithSaveModeSave_WritesTheChangeToTheSavedConfigurationFiles()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-save";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);

		// Act
		ConfigPushResultV2 saved = await PushAsync(host, target, DescribePort(port, text, ConfigPushSaveMode.Save), cancellationToken);
		string inFiles = await FrrVtysh.SavedConfigurationAsync(lab, text, cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port, ConfigPushSaveMode.Save), cancellationToken);
		string afterRemoval = await FrrVtysh.SavedConfigurationAsync(lab, text, cancellationToken);

		// Assert
		Assert.True(saved.Outcome == ConfigPushOutcome.Applied, Describe(saved));
		Assert.True(saved.Saved);
		Assert.Matches($@"^/etc/frr/\w+\.conf: description {text}$", inFiles);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.True(removed.Saved);
		Assert.Equal("absent", afterRemoval);
	}

	#endregion
}
