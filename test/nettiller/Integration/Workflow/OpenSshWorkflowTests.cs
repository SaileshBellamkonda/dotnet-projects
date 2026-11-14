// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The workflows against a real OpenSSH server (a Testcontainers container, or the bring-your-own host of <c>NETTILLER_IT_HOST</c>): a Linux host with a real shell, real
/// files and a real <c>sed</c>. The scripted devices prove the wiring for every platform; this proves that the linux driver, the push flow and its rollback work against the
/// real thing. Tests that change the host use a file of their own under <c>/tmp</c>. Skipped, with the reason, when there is no server.
/// </summary>
/// <param name="ssh">The SSH server of the test run.</param>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpenSshWorkflowTests(SshTargetFixture ssh, NetTillerPostgreSqlFixture postgres)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	// The linux driver enters "configuration mode" with sudo -s, which needs the sudo password as the enable secret (a bring-your-own host without one runs unelevated). Only a test
	// that writes passes it (elevate: true): elevating changes the host (a sudo lecture in its log, a root shell), which a test that only reads must not do, whatever the host.
	private static WorkflowHostOptions Options(SshTarget target, string? configFile = null, bool elevate = false) => new()
	{
		Domains = [new WorkflowDomain(null, target.User, target.Password, elevate ? target.Secret : null, target.HostKeyFingerprintSha256)],
		ConfigureSsh = (_, ssh) => ssh.HostKeyFingerprints[target.PinKey] = target.HostKeyFingerprintSha256,
		ConfigureCore = (_, core) => core.DeviceType = target.DeviceType,
		LinuxRunningConfigCommand = configFile is null ? "cat /etc/hostname" : $"cat {configFile}",
	};

	private static string Describe(ConfigPushResultV2 result) => $"{result.Outcome}: {result.ErrorCode}: {result.Error}";

	private static DeviceTargetV2 Target(SshTarget target) => new("openssh", target.Host, target.Port, target.DeviceType);

	private static ConfigVerifyV2 Verify(string file, string marker) => new([$"cat {file}"], [Regex.Escape(marker)])
	{
		Timeout = TimeSpan.FromSeconds(4),
		Interval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromSeconds(1),
	};

	#region Commands

	/// <summary>
	/// Verifies device runs against a real OpenSSH server: the output of a real command comes back through the workflow, the run does not elevate (a test that only reads must not
	/// <c>sudo</c> on a host it may not write to), and the configured password appears nowhere in what the run left behind.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnARealOpenSshServer_ReturnsTheOutputOfARealCommand()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		SshTarget target = await ssh.RequireAsync();
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(Options(target), testToken);

		// Act
		WorkflowRun<DeviceRunResultV2> run = await host.RunDeviceAsync(new DeviceRunInputV2(Target(target), new CommandRunSpecV2(["uname -s", "echo nt-it-real-shell", "id -u"])) { Retry = WorkflowOperations.Retry(1) }, testToken);

		// Assert
		DeviceCommandBatchResultV2 batch = run.Succeeded().Commands!;
		Assert.Contains("Linux", batch.Results[0].Output, StringComparison.Ordinal);
		Assert.Equal("nt-it-real-shell", batch.Results[1].Output?.Trim());
		if (!string.Equals(target.User, "root", StringComparison.Ordinal))
		{
			Assert.NotEqual("0", batch.Results[2].Output?.Trim());
		}

		Assert.Contains(target.Password, host.Secrets);
	}

	#endregion

	#region Push

	/// <summary>
	/// Verifies a configuration push against a real Linux host with a real file: the change is applied and verified, the same push is then <c>AlreadyApplied</c> because the guard finds the line in the
	/// real file, and a change that cannot pass its verification is rolled back with a real <c>sed</c>, leaving the file as it was.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnARealLinuxHost_AppliesThenIsAlreadyAppliedThenRollsBack()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		SshTarget target = await ssh.RequireAsync(writes: true);
		string file = "/tmp/nt-it-" + Guid.NewGuid().ToString("N") + ".conf";
		const string BASELINE = "app_name=nt-it";
		const string MARKER = "db_host=10.0.0.9";
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(Options(target, file, elevate: true), testToken);
		DeviceTargetV2 device = Target(target);
		ConfigChangeV2 change = new([$"echo '{MARKER}' >> {file}"])
		{
			Guard = new DeviceConfigGuardV2($"cat {file}", SkipIfMatches: Regex.Escape(MARKER)),
			Verify = Verify(file, MARKER),
			RollbackCommands = [$"sed -i '/{MARKER}/d' {file}"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "No such file|not found|Permission denied",
		};
		ConfigChangeV2 broken = new([$"echo 'unexpected=1' >> {file}"])
		{
			Verify = Verify(file, "this-never-appears"),
			RollbackCommands = [$"sed -i '/unexpected=1/d' {file}"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "No such file|not found|Permission denied",
		};

		// The file is ours, and the container goes away anyway; a bring-your-own host must not keep it. The cleanup is best effort, and it never replaces the failure of the body:
		// an assertion of its own run (the secret scan of its history) surfaces only when the body succeeded.
		await BestEffortCleanup.RunAsync(
			async () =>
			{
				// The file starts with one line: a configuration that reads back empty is refused ("no text was captured"), and the push reads the configuration before and after.
				_ = (await host.RunDeviceAsync(new DeviceRunInputV2(device, new CommandRunSpecV2([$"echo '{BASELINE}' > {file}"])) { Retry = WorkflowOperations.Retry(1) }, testToken)).Succeeded();

				// Act
				WorkflowRun<ConfigPushResultV2> applied = await host.RunPushAsync(new ConfigPushInputV2(device, change) { Retry = WorkflowOperations.Retry(1) }, testToken);
				WorkflowRun<ConfigPushResultV2> again = await host.RunPushAsync(new ConfigPushInputV2(device, change) { Retry = WorkflowOperations.Retry(1) }, testToken);
				WorkflowRun<ConfigPushResultV2> rolledBack = await host.RunPushAsync(new ConfigPushInputV2(device, broken) { Retry = WorkflowOperations.Retry(1) }, testToken);
				DeviceRunResultV2 content = (await host.RunDeviceAsync(new DeviceRunInputV2(device, new CommandRunSpecV2([$"cat {file}"])) { Retry = WorkflowOperations.Retry(1) }, testToken)).Succeeded();

				// Assert
				Assert.True(applied.Completed.Outcome == ConfigPushOutcome.Applied, Describe(applied.Completed));
				Assert.True(applied.Completed.ChangeApplied);
				Assert.NotEqual(applied.Completed.BeforeSha256, applied.Completed.AfterSha256);
				Assert.True(again.Completed.Outcome == ConfigPushOutcome.AlreadyApplied, Describe(again.Completed));
				Assert.Equal(0, again.History.Scheduled(WorkflowOperations.SEND_CONFIG));
				Assert.True(rolledBack.Completed.Outcome == ConfigPushOutcome.RolledBack, Describe(rolledBack.Completed));
				Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, rolledBack.Completed.ErrorCode);

				string text = Assert.Single(content.Commands!.Results).Output!;
				Assert.Equal([BASELINE, MARKER], text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
			},
			cleanupToken => host.RunDeviceAsync(new DeviceRunInputV2(device, new CommandRunSpecV2([$"rm -f {file}"])) { Retry = WorkflowOperations.Retry(1) }, cleanupToken),
			TimeSpan.FromSeconds(30));
	}

	/// <summary>
	/// Verifies the unknown state against a real shell: the second line of the change is a command the host does not have, and so is the inverse line, so the first line stays in the real file and the push cannot say
	/// what state the host is in. It ends <c>Failed</c> as partially applied, with the rollback attempted and the advice in front of its error.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_OnARealLinuxHostWhoseRollbackIsRejected_EndsFailedPartiallyAppliedWithTheAdvice()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		SshTarget target = await ssh.RequireAsync(writes: true);
		string file = "/tmp/nt-it-" + Guid.NewGuid().ToString("N") + ".conf";
		const string BASELINE = "app_name=nt-it";
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(Options(target, file, elevate: true), testToken);
		DeviceTargetV2 device = Target(target);
		ConfigChangeV2 change = new([$"echo 'partial=1' >> {file}", "nt-it-no-such-command"])
		{
			RollbackCommands = ["nt-it-no-such-command-either"],
			SaveMode = ConfigPushSaveMode.None,
			ErrorPattern = "not found|No such file|Permission denied",
		};

		await BestEffortCleanup.RunAsync(
			async () =>
			{
				_ = (await host.RunDeviceAsync(new DeviceRunInputV2(device, new CommandRunSpecV2([$"echo '{BASELINE}' > {file}"])) { Retry = WorkflowOperations.Retry(1) }, testToken)).Succeeded();

				// Act
				WorkflowRun<ConfigPushResultV2> run = await host.RunPushAsync(new ConfigPushInputV2(device, change) { Retry = WorkflowOperations.Retry(1) }, testToken);
				DeviceRunResultV2 content = (await host.RunDeviceAsync(new DeviceRunInputV2(device, new CommandRunSpecV2([$"cat {file}"])) { Retry = WorkflowOperations.Retry(1) }, testToken)).Succeeded();

				// Assert
				ConfigPushResultV2 result = run.Completed;
				Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
				Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
				Assert.True(result.RollbackAttempted, Describe(result));
				Assert.True(result.PartiallyApplied, Describe(result));
				Assert.StartsWith("The device may not be in its pre-change state.", result.Error, StringComparison.Ordinal);

				string text = Assert.Single(content.Commands!.Results).Output!;
				Assert.Equal([BASELINE, "partial=1"], text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
			},
			cleanupToken => host.RunDeviceAsync(new DeviceRunInputV2(device, new CommandRunSpecV2([$"rm -f {file}"])) { Retry = WorkflowOperations.Retry(1) }, cleanupToken),
			TimeSpan.FromSeconds(30));
	}

	#endregion
}
