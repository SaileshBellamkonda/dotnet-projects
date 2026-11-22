// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Harness;

using static GoldBull.NetTiller.Workflow.NetTillerWorkflowConstants;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Runs each of the nine workflows on the harness with an input that has more than one fault, and checks that it fails with one <see cref="ArgumentException"/> that names every
/// fault, before anything is scheduled: no step call, no timer, no child workflow.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowInputFailureTests
{
	private static readonly DeviceTargetV2 _nameless = new(" ", "r1");
	private static readonly DeviceTargetV2[] _noTargets = [];
	private static readonly DeviceRetryPolicyV2 _badRetry = new() { MaxAttempts = 0 };

	private static (string Name, string Version, object Input, string[] Problems) Case(string workflow) => workflow switch
	{
		"wait" => (WORKFLOW_DEVICE_WAIT_NAME, WORKFLOW_DEVICE_WAIT_VERSION, new DeviceWaitInputV2(_nameless) { Interval = TimeSpan.Zero }, ["The target name is required.", "The polling intervals must be positive."]),
		"run" => (WORKFLOW_DEVICE_RUN_NAME, WORKFLOW_DEVICE_RUN_VERSION, new DeviceRunInputV2(_nameless, new CommandRunSpecV2([])), ["The target name is required.", "At least one line is required in the command list."]),
		"fleet-run" => (WORKFLOW_FLEET_RUN_NAME, WORKFLOW_FLEET_RUN_VERSION, new FleetRunInputV2(_noTargets, NetTillerWorkflowTestData.ShowSpec) { Retry = _badRetry }, ["At least one target is required.", "The retry policy needs at least one attempt."]),
		"backup" => (WORKFLOW_CONFIG_BACKUP_NAME, WORKFLOW_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(_nameless) { Sources = [] }, ["The target name is required.", "At least one configuration source is required."]),
		"fleet-backup" => (WORKFLOW_FLEET_BACKUP_NAME, WORKFLOW_FLEET_BACKUP_VERSION, new FleetBackupInputV2(_noTargets) { Sources = [], MaxParallel = 0 }, ["At least one target is required.", "At least one configuration source is required.", "The wave size (maximum parallelism) must be at least 1."]),
		"scheduled-backup" => (WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, new FleetScheduledBackupInputV2(_noTargets) { Interval = TimeSpan.Zero, MaxIterations = 0 }, ["At least one target is required.", "The polling intervals must be positive.", "MaxIterations must be at least 1 or null."]),
		"push" => (WORKFLOW_CONFIG_PUSH_NAME, WORKFLOW_CONFIG_PUSH_VERSION, new ConfigPushInputV2(_nameless, new ConfigChangeV2([" "])), ["The target name is required.", "Line #0 of the change commands is blank."]),
		"fleet-push" => (WORKFLOW_FLEET_PUSH_NAME, WORKFLOW_FLEET_PUSH_VERSION, new FleetPushInputV2(_noTargets, new ConfigChangeV2([])) { CanaryCount = -1 }, ["At least one target is required.", "At least one line is required in the change commands.", "The canary count must not be negative."]),
		"port-down" => (WORKFLOW_PORT_DOWN_NAME, WORKFLOW_PORT_DOWN_VERSION, new PortDownInputV2(_nameless, ["Gi0/1; reload"]) { MaxBounceAttempts = 9 }, ["The target name is required.", "Interface #0 is not a valid interface name.", "The maximum bounce attempts must be between 1 and 3."]),
		_ => throw new ArgumentOutOfRangeException(nameof(workflow), workflow, null),
	};

	/// <summary>
	/// Verifies, for each workflow, that an input with several faults fails the instance with a message that names all of them, and that nothing was scheduled: no step ran,
	/// no timer was armed, and no child started.
	/// </summary>
	/// <param name="workflow">Which workflow to run.</param>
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
	public async Task Workflow_InputWithSeveralFaults_FailsWithEveryProblemBeforeSchedulingAnything(string workflow)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(workflow);
		(string name, string version, object input, string[] problems) = Case(workflow);
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();

		// Act
		HarnessRun<object> run = await harness.RunAsync<object>(name, version, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<WorkflowEvent> history = harness.GetHistory(run.Instance);
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.All(problems, problem => Assert.Contains(problem, run.FailureDetails?.ErrorMessage, StringComparison.Ordinal));
		Assert.Contains("ArgumentException", run.FailureDetails?.ErrorType, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
		Assert.Equal(0, NetTillerWorkflowTestData.TimerCount(history));
		Assert.Equal(0, NetTillerWorkflowTestData.ChildCount(history));
		Assert.Empty(history.OfType<StepScheduledRecord>());
	}

	/// <summary>
	/// Verifies that the problems of one input are joined into a single bounded message: a fleet of many broken targets reports the first twenty problems, not a hundred.
	/// </summary>
	[Fact]
	public async Task Workflow_InputWithManyFaults_FailsWithABoundedMessage()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		DeviceTargetV2[] broken = [.. Enumerable.Range(0, 100).Select(static index => new DeviceTargetV2("broken-target-number-" + index.ToString(CultureInfo.InvariantCulture), ""))];
		FleetRunInputV2 input = new(broken, NetTillerWorkflowTestData.ShowSpec);

		// Act
		HarnessRun<object> run = await harness.RunAsync<object>(WORKFLOW_FLEET_RUN_NAME, WORKFLOW_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		string message = run.FailureDetails!.ErrorMessage;
		Assert.Contains("Target #0: The target host is required.", message, StringComparison.Ordinal);
		Assert.Equal(MAX_VALIDATION_MESSAGES, message.Split("The target host is required.").Length - 1);
		Assert.DoesNotContain("broken-target-number", message, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}
}
