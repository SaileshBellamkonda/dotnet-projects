// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Config/Push</c>, on platforms without a commit model (a Linux host and Cisco IOS): the guard, the backup, the change, the verification with its durable
/// timers, the rollback and the save, each step a separate step on its own SSH connection to a device whose state outlives the connections.
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PushWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	// The timeout counts the latency of every attempt (a new SSH connection, a login and the command), which is well under a second on a quiet machine and several seconds on a busy
	// one. So no assertion here depends on how many attempts fit into it: a verification that passes does so at whatever attempt the device lets it (see the readiness probe), and only
	// a verification that can never pass waits the timeout out, and is asserted to have been read at least once.
	private static ConfigVerifyV2 QuickVerify(string command, params IReadOnlyList<string> expect) => Verify(TimeSpan.FromSeconds(3), command, expect);

	private static ConfigVerifyV2 Verify(TimeSpan timeout, string command, params IReadOnlyList<string> expect) => new([command], expect)
	{
		Timeout = timeout,
		Interval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromSeconds(1),
	};

	private static ConfigChangeV2 LinuxChange(string marker) => new([$"echo '{marker}' >> {SimulatedDevices.LINUX_CONFIG_PATH}"])
	{
		Guard = new DeviceConfigGuardV2($"cat {SimulatedDevices.LINUX_CONFIG_PATH}", SkipIfMatches: Regex.Escape(marker)),
		Verify = QuickVerify($"cat {SimulatedDevices.LINUX_CONFIG_PATH}", Regex.Escape(marker)),
		RollbackCommands = [$"sed -i '/{marker}/d' {SimulatedDevices.LINUX_CONFIG_PATH}"],
		SaveMode = ConfigPushSaveMode.None,
		ErrorPattern = "command not found",
	};

	#region Linux

	/// <summary>
	/// Verifies the whole sequence on a Linux host: the change is applied and verified (the applied line is there for the verification's own connection to read), then the same
	/// push again finds the guard satisfied and ends <c>AlreadyApplied</c> without sending anything, and a change whose verification can never pass is rolled back. How often the
	/// verification is polled is not asserted here, because it depends on the latency of the connections; the test of the readiness probe covers it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinux_AppliesThenIsAlreadyAppliedThenRollsBackAChangeThatFailsVerification()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), cancellationToken: testToken);
		DeviceTargetV2 target = WorkflowOperations.Target(device, "linux");
		const string MARKER = "db_host=10.0.0.9";

		// Act
		WorkflowRun<ConfigPushResultV2> applied = await Host.RunPushAsync(new ConfigPushInputV2(target, LinuxChange(MARKER)) { Retry = WorkflowOperations.Retry(1) }, testToken);
		WorkflowRun<ConfigPushResultV2> again = await Host.RunPushAsync(new ConfigPushInputV2(target, LinuxChange(MARKER)) { Retry = WorkflowOperations.Retry(1) }, testToken);
		ConfigChangeV2 broken = new(["echo 'unexpected=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH])
		{
			Verify = QuickVerify($"cat {SimulatedDevices.LINUX_CONFIG_PATH}", "this-never-appears"),
			RollbackCommands = [$"sed -i '/unexpected=1/d' {SimulatedDevices.LINUX_CONFIG_PATH}"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};
		WorkflowRun<ConfigPushResultV2> rolledBack = await Host.RunPushAsync(new ConfigPushInputV2(target, broken) { Retry = WorkflowOperations.Retry(1) }, testToken);

		// Assert: first run
		ConfigPushResultV2 first = applied.Completed;
		Assert.Equal(ConfigPushOutcome.Applied, first.Outcome);
		Assert.True(first.ChangeApplied);
		Assert.False(first.RollbackAttempted);
		Assert.False(first.Saved);
		Assert.NotNull(first.BeforeSha256);
		Assert.NotNull(first.AfterSha256);
		Assert.NotEqual(first.BeforeSha256, first.AfterSha256);
		Assert.Null(first.ErrorCode);
		Assert.Equal(1, applied.History.Scheduled(WorkflowOperations.SEND_CONFIG));
		Assert.Equal(0, applied.History.FailedCount());

		// Assert: second run
		ConfigPushResultV2 second = again.Completed;
		Assert.Equal(ConfigPushOutcome.AlreadyApplied, second.Outcome);
		Assert.False(second.ChangeApplied);
		Assert.Equal(0, again.History.Scheduled(WorkflowOperations.SEND_CONFIG));
		Assert.Single(store.Lines, line => line == MARKER);

		// Assert: third run
		ConfigPushResultV2 third = rolledBack.Completed;
		Assert.Equal(ConfigPushOutcome.RolledBack, third.Outcome);
		Assert.True(third.RollbackAttempted);
		Assert.False(third.ChangeApplied);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, third.ErrorCode);
		Assert.True(third.VerifyAttempts >= 1, $"The verification should have been read before it was given up on ({third.VerifyAttempts} attempts).");
		Assert.DoesNotContain(store.Lines, static line => line.Contains("unexpected=1", StringComparison.Ordinal));
		Assert.Contains(MARKER, store.Lines);
	}

	/// <summary>
	/// Verifies that a verification that does not pass at first is polled on a durable timer until it does, however long each connection takes: the device answers its readiness probe
	/// <c>pending</c> twice and then <c>ready</c>, so the verification passes at its third attempt whatever the latency of the connections that make them (its timeout is far longer
	/// than any latency, so it is never the reason the polling stops). The count the device kept must equal the attempts the workflow reports, and the two waits between the
	/// attempts are two durable timers.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinuxWhoseVerificationIsPendingAtFirst_PollsOnADurableTimerUntilItPasses()
	{
		// Arrange
		ConfigStore store = new() { PendingReadinessReads = 2 };
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["echo 'poll=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH])
		{
			Verify = Verify(TimeSpan.FromSeconds(60), SimulatedDevices.LINUX_READINESS_COMMAND, "ready"),
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "linux"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.ChangeApplied);
		Assert.False(result.RollbackAttempted);
		Assert.Null(result.ErrorCode);
		Assert.Equal(3, result.VerifyAttempts);
		Assert.Equal(3, store.ReadinessReads);
		Assert.True(run.History.TimerCreatedCount() >= 2, "The interval between two attempts of the verification is a durable timer.");
		Assert.Contains("poll=1", store.Lines);
	}

	/// <summary>
	/// Verifies that a line the device rejects fails the push as <c>ConfigRejected</c>, that the lines before it are rolled back in the same session, and that the failure crossed
	/// the wire as an <c>[NT:ConfigRejected]</c> result and not as a step failure that the engine would have retried.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinuxWithALineTheDeviceRejects_EndsConfigRejectedAndTheEarlierLinesAreRolledBack()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["echo 'partial=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH, "definitely-not-a-command"])
		{
			RollbackCommands = [$"sed -i '/partial=1/d' {SimulatedDevices.LINUX_CONFIG_PATH}"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "linux"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.True(result.RollbackAttempted);
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.False(result.PartiallyApplied);
		Assert.DoesNotContain(store.Lines, static line => line.Contains("partial=1", StringComparison.Ordinal));
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
	}

	/// <summary>
	/// Verifies that a rejected FIRST line runs no rollback, through a real session: the device accepted nothing, so the inverse lines could only remove configuration that was
	/// there before (the rollback line here would leave a marker behind if it ran). The push ends <c>Failed</c> with <c>ConfigRejected</c>, without a rollback, and is not flagged
	/// as partially applied.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinuxWithTheFirstLineRejected_RunsNoRollbackAndIsNotPartiallyApplied()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["definitely-not-a-command", "echo 'later=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH])
		{
			RollbackCommands = ["echo 'rolled-back=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "linux"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.PartiallyApplied);
		Assert.False(result.ChangeApplied);
		Assert.DoesNotContain(store.Lines, static line => line.Contains("rolled-back=1", StringComparison.Ordinal) || line.Contains("later=1", StringComparison.Ordinal));
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
	}

	/// <summary>
	/// Verifies the state a failed rollback leaves: the second line is rejected, the inverse line is rejected too, so the first line is still on the device and the push cannot say what state it is in. It ends
	/// <c>Failed</c>, flagged as partially applied, with the rollback attempted, and its error starts with the advice to read the device before sending anything to it again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinuxWhoseRollbackIsRejectedToo_EndsFailedPartiallyAppliedWithTheAdviceToReadTheDevice()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["echo 'partial=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH, "definitely-not-a-command"])
		{
			RollbackCommands = ["also-not-a-command"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "linux"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.True(result.PartiallyApplied);
		Assert.StartsWith("The device may not be in its pre-change state. Read its configuration before sending anything to it again.", result.Error, StringComparison.Ordinal);
		Assert.Contains(store.Lines, static line => line.Contains("partial=1", StringComparison.Ordinal));
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
	}

	/// <summary>
	/// Verifies the other way to an unknown state: a change that is applied, whose verification can never pass, and that has no rollback to run. The change is still on the device, so the push ends <c>Failed</c>
	/// with the change reported as applied and the advice in front of its error, and it does not claim to have rolled anything back.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinuxWhoseVerificationNeverPassesAndHasNoRollback_EndsFailedWithTheChangeStillOnTheDevice()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["echo 'unverified=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH])
		{
			Verify = QuickVerify($"cat {SimulatedDevices.LINUX_CONFIG_PATH}", "this-never-appears"),
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "linux"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.False(result.RollbackAttempted);
		Assert.True(result.ChangeApplied);
		Assert.StartsWith("The device may not be in its pre-change state.", result.Error, StringComparison.Ordinal);
		Assert.Contains(store.Lines, static line => line.Contains("unverified=1", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the state a dropped connection leaves: the device executes the first line and drops the connection when the second one arrives, so the step can neither finish the change nor undo it. The
	/// failure is raised by the step (there is no result to read), and the push still ends <c>Failed</c> with the device in an unknown state: flagged as partially applied, the advice in front of its error,
	/// the first line still in the configuration.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnLinuxWhoseConnectionDropsInTheMiddleOfTheChange_EndsFailedPartiallyAppliedWithTheAdvice()
	{
		// Arrange
		ConfigStore store = new();
		ScriptedServerOptions options = new() { Fault = new ScriptedFault { Text = "dropped by the test", Stage = ScriptedFaultStage.ShellLine, LinePrefix = "echo 'second=1'" } };
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), options, cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["echo 'first=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH, "echo 'second=1' >> " + SimulatedDevices.LINUX_CONFIG_PATH])
		{
			RollbackCommands = [$"sed -i '/first=1/d' {SimulatedDevices.LINUX_CONFIG_PATH}"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "command not found",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "linux"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, $"{result.Outcome} {result.ErrorCode} {result.Error}");
		Assert.True(result.PartiallyApplied, $"{result.Outcome} {result.ErrorCode} applied={result.ChangeApplied} rb={result.RollbackAttempted} {result.Error}");
		Assert.StartsWith("The device may not be in its pre-change state.", result.Error, StringComparison.Ordinal);
		Assert.Contains(store.Lines, static line => line.Contains("first=1", StringComparison.Ordinal));
		Assert.DoesNotContain(store.Lines, static line => line.Contains("second=1", StringComparison.Ordinal));
		Assert.Equal(1, run.History.FailedCount());
	}

	#endregion

	#region Cisco IOS

	/// <summary>
	/// Verifies a push with a verification and a save on Cisco IOS: the change reaches the device's configuration, the verification reads it back over another connection, and
	/// the save is its own step that the device counted.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnCiscoIosWithSave_AppliesVerifiesAndSaves()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["interface Loopback5", "description nt-it-loopback"])
		{
			Verify = QuickVerify("show running-config", "description nt-it-loopback"),
			SaveMode = ConfigPushSaveMode.Save,
			ErrorPattern = "Invalid input",
		};

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "cisco_ios"), change) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.ChangeApplied);
		Assert.True(result.Saved);
		Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
		Assert.Contains("description nt-it-loopback", store.Lines);
		Assert.Equal(1, device.Devices.Sum(static scripted => scripted.SaveCount));
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SAVE_CONFIG));
	}

	#endregion
}
