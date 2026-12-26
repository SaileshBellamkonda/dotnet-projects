// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace GoldBull.Workflow.Testing;

/// <summary>
/// Sweeps the kinds of history the engine writes: each one has to replay without a finding against the code that wrote
/// it, as read from the store and as the history route answers it, at its end and between any two turns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplaySweepTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("FanOut", nameof(WorkflowStatus.Completed))]
	[InlineData("Timers", nameof(WorkflowStatus.Completed))]
	[InlineData("Calls", nameof(WorkflowStatus.Completed))]
	[InlineData("Family", nameof(WorkflowStatus.Completed))]
	[InlineData("Entities", nameof(WorkflowStatus.Completed))]
	[InlineData("Hashing", nameof(WorkflowStatus.Completed))]
	[InlineData("Versioned", nameof(WorkflowStatus.Completed))]
	[InlineData("Retrying", nameof(WorkflowStatus.Completed))]
	[InlineData("Throwing", nameof(WorkflowStatus.Failed))]
	[InlineData("FailingStep", nameof(WorkflowStatus.Failed))]
	[InlineData("Expiring", nameof(WorkflowStatus.Failed))]
	public async Task Replay_AWorkflowThatFinishes_HasNoFinding(string workflow, string status)
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, workflow).ConfigureAwait(true);

			await AssertEndsAsync(environment, instance, Enum.Parse<WorkflowStatus>(status)).ConfigureAwait(true);

			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Replay_EventReceives_HaveNoFinding()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, "Events").ConfigureAwait(true);

			// The second event arrives long before the workflow asks for it.
			await environment.Client.RaiseEventAsync(instance, "first", "one", Ct).ConfigureAwait(true);
			await environment.Client.RaiseEventAsync(instance, "second", "two", Ct).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Completed).ConfigureAwait(true);

			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Replay_Approvals_HaveNoFinding()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, "Approvals").ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			WorkflowApprovalQueryResult pending = await environment.Client.QueryApprovalsAsync(
				new WorkflowApprovalQuery { InstanceId = instance, Statuses = [WorkflowApprovalStatus.Pending] }, Ct).ConfigureAwait(true);
			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);

			await environment.Client.ResolveApprovalAsync(
				Assert.Single(pending.Approvals).Request.ApprovalId, new ApprovalResult(ApprovalDecision.Approve, "fine"), "lead", Ct).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Completed).ConfigureAwait(true);

			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Replay_EveryGenerationOfAContinuedWorkflow_HasNoFinding()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, "Looping", new Person { Name = "." }).ConfigureAwait(true);
			await environment.Client.RaiseEventAsync(instance, "note", "carried", Ct).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Completed).ConfigureAwait(true);

			WorkflowQueryResult executions = await Store(environment).QueryAsync(
				new WorkflowQuery { InstanceIdPrefix = instance, IncludePreviousExecutions = true }, Ct).ConfigureAwait(true);

			Assert.Equal(3, executions.Instances.Count);
			foreach (WorkflowSnapshot execution in executions.Instances)
			{
				await AssertReplaysAsync(environment, instance, execution.Instance.ExecutionId!).ConfigureAwait(true);
			}
		}
	}

	[Fact]
	public async Task Replay_ASuspendedAndResumedWorkflow_HasNoFinding()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, "Events").ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			await environment.Client.SuspendAsync(instance, "pause", Ct).ConfigureAwait(true);
			await environment.Client.RaiseEventAsync(instance, "first", "one", Ct).ConfigureAwait(true);
			await environment.Client.RaiseEventAsync(instance, "second", "two", Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);

			// Suspended with events held back.
			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);

			await environment.Client.ResumeAsync(instance, "go on", Ct).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Completed).ConfigureAwait(true);

			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData("Events")]
	[InlineData("Timers")]
	[InlineData("Approvals")]
	public async Task Replay_ATerminatedWorkflow_HasNoFinding(string workflow)
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, workflow).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);

			await environment.Client.TerminateAsync(instance, "enough", Ct).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Terminated).ConfigureAwait(true);

			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Replay_ARewoundWorkflow_HasNoFinding()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, "FailingOnce").ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Failed).ConfigureAwait(true);
			await AssertReplaysAsync(environment, instance).ConfigureAwait(true);

			await environment.Client.RewindAsync(instance, "try again", Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Completed).ConfigureAwait(true);

			// The rewritten history is not one the instance grew turn by turn.
			await AssertReplaysAsync(environment, instance, betweenTurns: false).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Replay_ARerunWorkflow_HasNoFinding()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, "FanOut").ConfigureAwait(true);
			WorkflowSnapshot first = await environment.WaitForCompletionAsync(instance, Ct).ConfigureAwait(true);
			IReadOnlyList<WorkflowHistoryEnvelope> records = await Store(environment).GetHistoryEventsAsync(instance, first.Instance.ExecutionId!, Ct).ConfigureAwait(true);
			long lastStep = records.Last(static record => record.Payload.Contains("\"StepScheduled\"", StringComparison.Ordinal)).SequenceNumber;

			await environment.Client.RerunFromAsync(instance, first.Instance.ExecutionId!, lastStep, "again", Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			WorkflowSnapshot second = await environment.WaitForCompletionAsync(instance, Ct).ConfigureAwait(true);

			Assert.NotEqual(first.Instance.ExecutionId, second.Instance.ExecutionId);
			await AssertReplaysAsync(environment, instance, betweenTurns: false).ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData("FanOut")]
	[InlineData("Family")]
	[InlineData("Entities")]
	[InlineData("Hashing")]
	public async Task Replay_WithTheSerializerOfTheHost_HasNoFinding(string workflow)
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			ReplaySweepWorkflows.Register,
			new WorkflowTestEnvironmentOptions { ConfigureServices = static services => services.AddSingleton<IPayloadSerializer>(new StringifyingSerializer()) },
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instance = await StartWorkflowAsync(environment, workflow).ConfigureAwait(true);
			await AssertEndsAsync(environment, instance, WorkflowStatus.Completed).ConfigureAwait(true);

			await AssertReplaysAsync(environment, instance, serializer: new StringifyingSerializer()).ConfigureAwait(true);
		}
	}

	private static Task<WorkflowTestEnvironment> StartAsync()
		=> WorkflowTestEnvironment.StartAsync(ReplaySweepWorkflows.Register, cancellationToken: Ct);

	private static async Task<string> StartWorkflowAsync(WorkflowTestEnvironment environment, string workflow, Person? input = null)
		=> (await environment.Client.StartWorkflowAsync(workflow, "1", input ?? new Person { Name = "Ada" }, Ct).ConfigureAwait(true)).InstanceId;

	private static async Task AssertEndsAsync(WorkflowTestEnvironment environment, string instance, WorkflowStatus status)
	{
		WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance, Ct).ConfigureAwait(true);
		Assert.True(state.Status == status, $"{state.Name} ended as {state.Status}: {state.FailureDetails?.ErrorMessage}");
	}

	private static IWorkflowStore Store(WorkflowTestEnvironment environment)
		=> (IWorkflowStore)environment.Services.GetService(typeof(IWorkflowStore))!;

	private static async Task AssertReplaysAsync(
		WorkflowTestEnvironment environment,
		string instance,
		string? executionId = null,
		bool betweenTurns = true,
		IPayloadSerializer? serializer = null)
	{
		executionId ??= (await environment.Client.GetStateAsync(instance, cancellationToken: Ct).ConfigureAwait(true))!.Instance.ExecutionId!;
		WorkflowReplayer replayer = new(ReplaySweepWorkflows.Register, services =>
		{
			if (serializer is not null)
			{
				services.AddSingleton(serializer);
			}
		});

		WorkflowHistory stored = await WorkflowHistory.FromStoreAsync(Store(environment), instance, executionId, Ct).ConfigureAwait(true);
		AssertReplayed(replayer, stored, "as stored");

		IReadOnlyList<WorkflowHistoryEnvelope> records = await Store(environment).GetHistoryEventsAsync(instance, executionId, Ct).ConfigureAwait(true);
		AssertReplayed(replayer, AsAnswered(records), "as the route answers it");

		// What a running instance held between two turns: everything before the start of a later turn.
		int[] turns = [.. records.Index().Where(static record => record.Item.Payload.Contains("\"eventType\":\"TurnStarted\"", StringComparison.Ordinal)).Select(static record => record.Index)];
		Assert.NotEmpty(turns);
		foreach (int end in betweenTurns ? turns.Where(static index => index > 0) : [])
		{
			AssertReplayed(replayer, AsAnswered([.. records.Take(end)]), $"before the turn at record {end}");
		}
	}

	private static void AssertReplayed(WorkflowReplayer replayer, WorkflowHistory history, string which)
	{
		Assert.Null(history.UnreadableReason);
		WorkflowReplayResult result = replayer.Replay(history);
		Assert.True(result.Outcome == WorkflowReplayOutcome.Replayed, $"The history {which}: {result.Outcome}. {result.Message}");
	}

	// The history route leaves out the results of global steps, which a replay then computes again.
	private static WorkflowHistory AsAnswered(IReadOnlyList<WorkflowHistoryEnvelope> records)
		=> WorkflowHistory.FromApiResponse(JsonSerializer.Serialize(records.Select(static record => new Dictionary<string, object>
		{
			["sequenceNumber"] = record.SequenceNumber,
			["raw"] = JsonSerializer.Deserialize<JsonElement>(WorkflowGlobalSteps.RemoveResults(record.Payload)),
		})));
}
