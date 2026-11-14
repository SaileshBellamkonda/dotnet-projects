// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Containers;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The deny lists under the workflows against a real OpenSSH server (the container of the Docker tier): a command or a configuration line that the list of the worker denies is never written to the server, and the run
/// reports the denial. The device-side trace is a file of the container that the commands append to; the test reads it from inside the container after the run, not through the worker. Every row has its control in the same test,
/// a worker whose list denies something else (the gate is registered and asked, and lets the command through) that runs the same input and leaves the line in the file, so a denial that only holds because nothing reached
/// the server for another reason cannot pass.
/// </summary>
/// <param name="ssh">The SSH server of the test run.</param>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GovernanceDenialWorkflowTests(SshTargetFixture ssh, NetTillerPostgreSqlFixture postgres)
{
	private const int TIMEOUT_MILLISECONDS = 360_000;

	private const string BASELINE = "app_name=nt-it";

	private const string UNRELATED_ENTRY = "nt-it-unrelated-entry";

	private static readonly string[] _baseline = [BASELINE];

	private static WorkflowHostOptions Options(SshTarget target, string file, string deniedEntry, bool elevate) => new()
	{
		Domains = [new WorkflowDomain(null, target.User, target.Password, elevate ? target.Secret : null, target.HostKeyFingerprintSha256)],
		ConfigureSsh = (_, ssh) => ssh.HostKeyFingerprints[target.PinKey] = target.HostKeyFingerprintSha256,
		ConfigureCore = (_, core) => core.DeviceType = target.DeviceType,
		LinuxRunningConfigCommand = $"cat {file}",
		ConfigureServices = services => services.AddNetTiller(configure: null).ConfigureDrivers(drivers => drivers.AddDangerousCommandLists(target.DeviceType, new DangerousCommandList { Commands = [deniedEntry] })),
	};

	private static DeviceTargetV2 Target(SshTarget target, string name = "openssh") => new(name, target.Host, target.Port, target.DeviceType);

	private static string Append(string file, string line) => $"echo '{line}' >> {file}";

	private static ConfigChangeV2 Change(string file, string line) => new([Append(file, line)])
	{
		Guard = new DeviceConfigGuardV2($"cat {file}", SkipIfMatches: Regex.Escape(line)),
		Verify = new ConfigVerifyV2([$"cat {file}"], [Regex.Escape(line)])
		{
			Timeout = TimeSpan.FromSeconds(4),
			Interval = TimeSpan.FromSeconds(1),
			BackoffCoefficient = 1.0,
			MaxInterval = TimeSpan.FromSeconds(1),
		},
		RollbackCommands = [$"sed -i '/{line}/d' {file}"],
		SaveMode = ConfigPushSaveMode.None,
		ErrorPattern = "No such file|not found|Permission denied",
	};

	private static async Task ResetAsync(IContainer container, string file, CancellationToken cancellationToken) =>
		_ = await container.ExecAsync(["sh", "-c", $"echo '{BASELINE}' > {file} && chmod 666 {file}"], cancellationToken);

	private static async Task<string[]> LinesAsync(IContainer container, string file, CancellationToken cancellationToken)
	{
		ExecResult result = await container.ExecAsync(["sh", "-c", $"cat {file}"], cancellationToken);
		return result.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	private static async Task RemoveAsync(IContainer container, string file) =>
		_ = await container.ExecAsync(["sh", "-c", $"rm -f {file}"], CancellationToken.None);

	#region Batch

	/// <summary>
	/// Verifies a command batch of a device run, which the workflow sends through a session and so is checked command by command: the command in front of the denied one runs (the documented limit), the denied one is never
	/// written to the server, and the run ends failed with the code of an unsupported request. The control worker runs both.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DeviceRun_WhenTheListDeniesACommandOfTheBatch_NeverWritesItToTheServer()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		(SshTarget target, IContainer container) = await ssh.RequireContainerAsync();
		string file = "/tmp/nt-deny-" + Guid.NewGuid().ToString("N") + ".conf";
		string allowed = "allowed=" + Guid.NewGuid().ToString("N");
		string denied = "denied=" + Guid.NewGuid().ToString("N");
		DeviceRunInputV2 input = new(Target(target), new CommandRunSpecV2([Append(file, allowed), Append(file, denied)])) { Retry = WorkflowOperations.Retry(1) };

		try
		{
			await ResetAsync(container, file, testToken);
			await using WorkflowIntegrationHost control = await postgres.StartHostAsync(Options(target, file, UNRELATED_ENTRY, elevate: false), testToken);
			await using WorkflowIntegrationHost governed = await postgres.StartHostAsync(Options(target, file, Append(file, denied), elevate: false), testToken);

			// Act
			DeviceRunResultV2 controlResult = (await control.RunDeviceAsync(input, testToken)).Succeeded();
			string[] controlLines = await LinesAsync(container, file, testToken);
			await ResetAsync(container, file, testToken);
			WorkflowRun<DeviceRunResultV2> run = await governed.RunDeviceAsync(input, testToken);
			string[] lines = await LinesAsync(container, file, testToken);

			// Assert
			Assert.Equal(DeviceOutcome.Succeeded, controlResult.Outcome);
			Assert.Equal([BASELINE, allowed, denied], controlLines);
			Assert.Equal(DeviceOutcome.Failed, run.Completed.Outcome);
			Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Completed.ErrorCode);
			Assert.Equal([BASELINE, allowed], lines);
		}
		finally
		{
			await RemoveAsync(container, file);
		}
	}

	#endregion

	#region Config push

	/// <summary>
	/// Verifies a configuration push: the line of the change is checked before anything is written, so the denied line is never written to the server, nothing is applied, no rollback is needed and the push ends
	/// failed with the code of an unsupported request. The control worker applies the same change and the line is in the file.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ConfigPush_WhenTheListDeniesALineOfTheChange_NeverWritesItToTheServer()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		(SshTarget target, IContainer container) = await ssh.RequireContainerAsync();
		string file = "/tmp/nt-deny-" + Guid.NewGuid().ToString("N") + ".conf";
		string line = "pushed=" + Guid.NewGuid().ToString("N");
		ConfigPushInputV2 input = new(Target(target), Change(file, line)) { Retry = WorkflowOperations.Retry(1) };

		try
		{
			await ResetAsync(container, file, testToken);
			await using WorkflowIntegrationHost control = await postgres.StartHostAsync(Options(target, file, UNRELATED_ENTRY, elevate: true), testToken);
			await using WorkflowIntegrationHost governed = await postgres.StartHostAsync(Options(target, file, Append(file, line), elevate: true), testToken);

			// Act
			ConfigPushResultV2 applied = (await control.RunPushAsync(input, testToken)).Completed;
			string[] controlLines = await LinesAsync(container, file, testToken);
			await ResetAsync(container, file, testToken);
			ConfigPushResultV2 denied = (await governed.RunPushAsync(input, testToken)).Completed;
			string[] lines = await LinesAsync(container, file, testToken);

			// Assert
			Assert.Equal(ConfigPushOutcome.Applied, applied.Outcome);
			Assert.Equal([BASELINE, line], controlLines);
			Assert.Equal(ConfigPushOutcome.Failed, denied.Outcome);
			Assert.Equal(DeviceErrorCodes.UNSUPPORTED, denied.ErrorCode);
			Assert.False(denied.ChangeApplied);
			Assert.False(denied.PartiallyApplied);
			Assert.Equal(_baseline, lines);
		}
		finally
		{
			await RemoveAsync(container, file);
		}
	}

	#endregion

	#region Fleet push

	/// <summary>
	/// Verifies a fleet push: the canary is a configuration push, so its denied line is never written to the server, the canary fails, the rollout halts there and the second device is not attempted. The control worker
	/// rolls the same change out to both devices (two names for the one server).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetPush_WhenTheListDeniesALineOfTheChange_HaltsAtTheCanaryAndNeverWritesItToTheServer()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		(SshTarget target, IContainer container) = await ssh.RequireContainerAsync();
		string file = "/tmp/nt-deny-" + Guid.NewGuid().ToString("N") + ".conf";
		string line = "rollout=" + Guid.NewGuid().ToString("N");
		FleetPushInputV2 input = new([Target(target, "openssh-1"), Target(target, "openssh-2")], Change(file, line)) { CanaryCount = 1, WaveSize = 1, PauseBetweenWaves = TimeSpan.Zero, Retry = WorkflowOperations.Retry(1) };

		try
		{
			await ResetAsync(container, file, testToken);
			await using WorkflowIntegrationHost control = await postgres.StartHostAsync(Options(target, file, UNRELATED_ENTRY, elevate: true), testToken);
			await using WorkflowIntegrationHost governed = await postgres.StartHostAsync(Options(target, file, Append(file, line), elevate: true), testToken);

			// Act
			FleetPushResultV2 rolled = (await control.RunFleetPushAsync(input, testToken)).Completed;
			string[] controlLines = await LinesAsync(container, file, testToken);
			await ResetAsync(container, file, testToken);
			FleetPushResultV2 halted = (await governed.RunFleetPushAsync(input, testToken)).Completed;
			string[] lines = await LinesAsync(container, file, testToken);

			// Assert
			Assert.False(rolled.CanaryHalted);
			Assert.Equal(2, rolled.Summary.Succeeded);
			Assert.Equal([BASELINE, line], controlLines);
			Assert.True(halted.CanaryHalted);
			Assert.Equal(0, halted.Summary.Succeeded);
			Assert.Equal(1, halted.Summary.Failed);
			Assert.Equal(1, halted.Summary.NotAttempted);
			Assert.Equal(DeviceErrorCodes.UNSUPPORTED, halted.Summary.Devices[0].ErrorCode);
			Assert.Equal("Canary device 'openssh-1' failed with Unsupported.", halted.Summary.AbortReason);
			Assert.Equal(_baseline, lines);
		}
		finally
		{
			await RemoveAsync(container, file);
		}
	}

	#endregion
}
