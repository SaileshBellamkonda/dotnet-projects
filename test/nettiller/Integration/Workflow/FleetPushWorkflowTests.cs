// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Fleet/Push</c>: a change rolled out to a fleet of stateful scripted Linux hosts, the canary first, then in waves, halting when the canary fails and
/// aborting when a wave exceeds the failure budget. Each device is a sub-workflow running the whole push (guard, backup, apply, verify, rollback).
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class FleetPushWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string MARKER = "rollout=ok-42";

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static ConfigChangeV2 Change() => new([$"echo '{MARKER}' >> {SimulatedDevices.LINUX_CONFIG_PATH}"])
	{
		Guard = new DeviceConfigGuardV2($"cat {SimulatedDevices.LINUX_CONFIG_PATH}", SkipIfMatches: Regex.Escape(MARKER)),
		Verify = new ConfigVerifyV2([$"cat {SimulatedDevices.LINUX_CONFIG_PATH}"], [Regex.Escape(MARKER)])
		{
			Timeout = TimeSpan.FromSeconds(3),
			Interval = TimeSpan.FromSeconds(1),
			BackoffCoefficient = 1.0,
			MaxInterval = TimeSpan.FromSeconds(1),
		},
		RollbackCommands = [$"sed -i '/{MARKER}/d' {SimulatedDevices.LINUX_CONFIG_PATH}"],
		SaveMode = ConfigPushSaveMode.None,
		ErrorPattern = "command not found",
	};

	private static async Task<(ConfigStore Store, ScriptedSshServer Server)> LinuxAsync(bool ignoreWrites = false, ScriptedServerOptions? options = null, CancellationToken cancellationToken = default)
	{
		ConfigStore store = new() { IgnoreWrites = ignoreWrites };
		return (store, await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(store), options, cancellationToken: cancellationToken));
	}

	#region Rollout

	/// <summary>
	/// Verifies a healthy rollout: the canary is changed alone, the rest follows in waves, every device ends with the change, and the summary counts each of them as succeeded.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetPush_WhenTheCanarySucceeds_ChangesEveryDeviceInWaves()
	{
		// Arrange
		List<(ConfigStore Store, ScriptedSshServer Server)> devices = [await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken), await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken), await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken), await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken)];
		try
		{
			List<DeviceTargetV2> targets = [.. devices.Select((device, index) => WorkflowOperations.Target(device.Server, "linux", $"host-{index + 1}"))];
			FleetPushInputV2 input = new(targets, Change()) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, Retry = WorkflowOperations.Retry(1) };

			// Act
			WorkflowRun<FleetPushResultV2> run = await Host.RunFleetPushAsync(input, TestContext.Current.CancellationToken);

			// Assert
			FleetPushResultV2 result = run.Completed;
			Assert.False(result.CanaryHalted);
			Assert.False(result.Summary.Aborted);
			Assert.Equal(4, result.Summary.Succeeded);
			Assert.Equal(0, result.Summary.Failed);
			Assert.Equal(0, result.Summary.NotAttempted);
			Assert.All(devices, device => Assert.Single(device.Store.Lines, line => line == MARKER));
			Assert.Equal(4, run.History.ChildInstanceIds.Count);
		}
		finally
		{
			foreach ((ConfigStore _, ScriptedSshServer server) in devices)
			{
				await server.DisposeAsync();
			}
		}
	}

	/// <summary>
	/// Verifies the canary halt: the canary accepts the change but cannot keep it (its writes are ignored, like a read-only disk), so its verification fails and the change is
	/// rolled back; the rollout stops there, and no other device is contacted or changed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetPush_WhenTheCanaryFailsItsVerification_HaltsBeforeAnyOtherDeviceIsTouched()
	{
		// Arrange
		(ConfigStore Store, ScriptedSshServer Server) canary = await LinuxAsync(ignoreWrites: true, cancellationToken: TestContext.Current.CancellationToken);
		List<(ConfigStore Store, ScriptedSshServer Server)> others = [await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken), await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken)];
		try
		{
			List<DeviceTargetV2> targets = [WorkflowOperations.Target(canary.Server, "linux", "canary"), .. others.Select((device, index) => WorkflowOperations.Target(device.Server, "linux", $"later-{index + 1}"))];
			FleetPushInputV2 input = new(targets, Change()) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, Retry = WorkflowOperations.Retry(1) };

			// Act
			WorkflowRun<FleetPushResultV2> run = await Host.RunFleetPushAsync(input, TestContext.Current.CancellationToken);

			// Assert
			FleetPushResultV2 result = run.Completed;
			Assert.True(result.CanaryHalted);
			Assert.True(result.Summary.Aborted);
			Assert.Equal(1, result.Summary.Failed);
			Assert.Equal(2, result.Summary.NotAttempted);
			FleetDeviceEntryV2 entry = Assert.Single(result.Summary.Devices);
			Assert.Equal("canary", entry.Name);
			Assert.True(entry.Failed);
			Assert.Equal(nameof(ConfigPushOutcome.RolledBack), entry.Outcome);
			Assert.All(others, device =>
			{
				Assert.Equal(0, device.Server.AcceptedSessions);
				Assert.Empty(device.Store.Lines);
			});
		}
		finally
		{
			await canary.Server.DisposeAsync();
			foreach ((ConfigStore _, ScriptedSshServer server) in others)
			{
				await server.DisposeAsync();
			}
		}
	}

	/// <summary>
	/// Verifies the canary halt on a device that cannot be logged in to: the push fails before it changes anything, the rollout stops, and the devices behind the canary are
	/// not contacted.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetPush_WhenTheCanaryRefusesTheLogin_HaltsWithAuthFailedAndTouchesNothingElse()
	{
		// Arrange
		ScriptedServerOptions refuse = new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { ["somebody-else"] = "another-password" } };
		(ConfigStore Store, ScriptedSshServer Server) canary = await LinuxAsync(options: refuse, cancellationToken: TestContext.Current.CancellationToken);
		(ConfigStore Store, ScriptedSshServer Server) later = await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken);
		try
		{
			FleetPushInputV2 input = new([WorkflowOperations.Target(canary.Server, "linux", "canary"), WorkflowOperations.Target(later.Server, "linux", "later")], Change())
			{
				CanaryCount = 1,
				PauseBetweenWaves = TimeSpan.Zero,
				Retry = WorkflowOperations.Retry(3),
			};

			// Act
			WorkflowRun<FleetPushResultV2> run = await Host.RunFleetPushAsync(input, TestContext.Current.CancellationToken);

			// Assert
			FleetPushResultV2 result = run.Completed;
			Assert.True(result.CanaryHalted);
			Assert.Equal(DeviceErrorCodes.AUTH_FAILED, Assert.Single(result.Summary.Devices).ErrorCode);
			Assert.Equal(1, result.Summary.NotAttempted);
			Assert.Equal(0, later.Server.AcceptedSessions);
			Assert.Empty(canary.Store.Lines);
		}
		finally
		{
			await canary.Server.DisposeAsync();
			await later.Server.DisposeAsync();
		}
	}

	/// <summary>
	/// Verifies the failure budget of the waves after the canary: with a budget of zero percent, one unreachable device in a wave aborts the rollout after that wave, and the
	/// device behind it is not attempted.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetPush_WhenAWaveExceedsTheFailureBudget_AbortsAfterThatWave()
	{
		// Arrange
		List<(ConfigStore Store, ScriptedSshServer Server)> devices = [await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken), await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken), await LinuxAsync(cancellationToken: TestContext.Current.CancellationToken)];
		try
		{
			List<DeviceTargetV2> targets =
			[
				WorkflowOperations.Target(devices[0].Server, "linux", "canary"),
				WorkflowOperations.Target(devices[1].Server, "linux", "wave-ok"),
				WorkflowOperations.Target(ClosedPorts.Reserve(), "linux", "wave-down"),
				WorkflowOperations.Target(devices[2].Server, "linux", "last"),
			];
			FleetPushInputV2 input = new(targets, Change()) { CanaryCount = 1, WaveSize = 2, MaxFailurePercent = 0, PauseBetweenWaves = TimeSpan.Zero, Retry = WorkflowOperations.Retry(1) };

			// Act
			WorkflowRun<FleetPushResultV2> run = await Host.RunFleetPushAsync(input, TestContext.Current.CancellationToken);

			// Assert
			FleetPushResultV2 result = run.Completed;
			Assert.False(result.CanaryHalted);
			Assert.True(result.Summary.Aborted);
			Assert.Equal(2, result.Summary.Succeeded);
			Assert.Equal(1, result.Summary.Failed);
			Assert.Equal(1, result.Summary.NotAttempted);
			Assert.Equal(0, devices[2].Server.AcceptedSessions);
			Assert.Empty(devices[2].Store.Lines);
		}
		finally
		{
			foreach ((ConfigStore _, ScriptedSshServer server) in devices)
			{
				await server.DisposeAsync();
			}
		}
	}

	#endregion
}
