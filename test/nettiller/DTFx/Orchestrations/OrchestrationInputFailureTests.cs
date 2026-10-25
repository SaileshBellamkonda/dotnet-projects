// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs each of the nine orchestrations on the real in-process engine with an input that has more than one fault, and checks that it fails with one <see cref="ArgumentException"/> that names every
/// fault, before anything is scheduled: no activity call, no timer, no child orchestration. Every run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationInputFailureTests
{
	private static readonly DeviceTargetV2 _nameless = new(" ", "r1");
	private static readonly DeviceTargetV2[] _noTargets = [];
	private static readonly DeviceRetryPolicyV2 _badRetry = new() { MaxAttempts = 0 };

	private static (string Name, string Version, object Input, string[] Problems) Case(string orchestration) => orchestration switch
	{
		"wait" => (ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, new DeviceWaitInputV2(_nameless) { Interval = TimeSpan.Zero }, ["The target name is required.", "The polling intervals must be positive."]),
		"run" => (ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, new DeviceRunInputV2(_nameless, new CommandRunSpecV2([])), ["The target name is required.", "At least one line is required in the command list."]),
		"fleet-run" => (ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, new FleetRunInputV2(_noTargets, OrchestrationTestData.ShowSpec) { Retry = _badRetry }, ["At least one target is required.", "The retry policy needs at least one attempt."]),
		"backup" => (ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(_nameless) { Sources = [] }, ["The target name is required.", "At least one configuration source is required."]),
		"fleet-backup" => (ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, new FleetBackupInputV2(_noTargets) { Sources = [], MaxParallel = 0 }, ["At least one target is required.", "At least one configuration source is required.", "The wave size (maximum parallelism) must be at least 1."]),
		"scheduled-backup" => (ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, new FleetScheduledBackupInputV2(_noTargets) { Interval = TimeSpan.Zero, MaxIterations = 0 }, ["At least one target is required.", "The polling intervals must be positive.", "MaxIterations must be at least 1 or null."]),
		"push" => (ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(_nameless, new ConfigChangeV2([" "])), ["The target name is required.", "Line #0 of the change commands is blank."]),
		"fleet-push" => (ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, new FleetPushInputV2(_noTargets, new ConfigChangeV2([])) { CanaryCount = -1 }, ["At least one target is required.", "At least one line is required in the change commands.", "The canary count must not be negative."]),
		"port-down" => (ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, new PortDownInputV2(_nameless, ["Gi0/1; reload"]) { MaxBounceAttempts = 9 }, ["The target name is required.", "Interface #0 is not a valid interface name.", "The maximum bounce attempts must be between 1 and 3."]),
		_ => throw new ArgumentOutOfRangeException(nameof(orchestration), orchestration, null),
	};

	/// <summary>
	/// Verifies, for each orchestration, that an input with several faults fails the instance with a message that names all of them, and that nothing was scheduled: the engine ran no activity,
	/// armed no timer and started no child.
	/// </summary>
	/// <param name="orchestration">Which orchestration to run.</param>
	[Theory]
	[InlineData("wait")]
	[InlineData("run")]
	[InlineData("fleet-run")]
	[InlineData("backup")]
	[InlineData("fleet-backup")]
	[InlineData("scheduled-backup")]
	[InlineData("push")]
	[InlineData("fleet-push")]
	[InlineData("port-down")]
	public async Task Orchestration_InputWithSeveralFaults_FailsWithEveryProblemBeforeSchedulingAnything(string orchestration)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(orchestration);
		(string name, string version, object input, string[] problems) = Case(orchestration);
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		HarnessRun<object> run = await harness.RunAsync<object>(name, version, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.All(problems, problem => Assert.Contains(problem, run.State.Output, StringComparison.Ordinal));
		Assert.Contains("ArgumentException", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
		Assert.Equal(0, OrchestrationTestData.TimerCount(history));
		Assert.Equal(0, OrchestrationTestData.ChildCount(history));
		Assert.Empty(history.OfType<TaskScheduledEvent>());
	}

	/// <summary>
	/// Verifies that the problems of one input are joined into a single bounded message: a fleet of many broken targets reports the first twenty problems, not a hundred.
	/// </summary>
	[Fact]
	public async Task Orchestration_InputWithManyFaults_FailsWithABoundedMessage()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] broken = [.. Enumerable.Range(0, 100).Select(static index => new DeviceTargetV2("broken-target-number-" + index.ToString(CultureInfo.InvariantCulture), ""))];
		FleetRunInputV2 input = new(broken, OrchestrationTestData.ShowSpec);

		// Act
		HarnessRun<object> run = await harness.RunAsync<object>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("Target #0: The target host is required.", run.State.Output, StringComparison.Ordinal);
		Assert.Equal(MAX_VALIDATION_MESSAGES, run.State.Output.Split("The target host is required.").Length - 1);
		Assert.DoesNotContain("broken-target-number", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}
}
