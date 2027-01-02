// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>Gets the store's limit facet, or skips the test for a store without one.</summary>
	private IWorkflowLimitStore RequireLimitStore()
	{
		Assert.SkipWhen(Store is not IWorkflowLimitStore, "The store does not implement IWorkflowLimitStore.");
		Assert.True(Store.SupportsStepLimits, "A store with the limit facet must accept the limit fields.");
		return (IWorkflowLimitStore)Store;
	}

	private static async Task SetConcurrencyAsync(IWorkflowLimitStore limits, string name, int maxConcurrent)
		=> Assert.True(await limits.SetLimitAsync(
			new WorkflowLimitDefinition { Name = name, MaxConcurrent = maxConcurrent },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static async Task SetRateAsync(IWorkflowLimitStore limits, string name, TimeSpan interval, int burst)
		=> Assert.True(await limits.SetLimitAsync(
			new WorkflowLimitDefinition { Name = name, RatePermits = 1, RatePeriod = interval, Burst = burst },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static async Task SetDefaultCapAsync(IWorkflowLimitStore limits, int maxRunning)
		=> Assert.True(await limits.SetFairnessSettingsAsync(
			new WorkflowFairnessSettings { DefaultMaxRunning = maxRunning },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static async Task SetCapAsync(IWorkflowLimitStore limits, string key, int maxRunning)
		=> Assert.True(await limits.SetFairnessKeyAsync(
			new WorkflowFairnessKey { Key = key, MaxRunning = maxRunning },
			cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false));

	private static string StepPayload(string name) => $$"""{"eventType":"StepScheduled","name":"{{name}}"}""";

	// The target is filled in by ScheduleAsync, which knows the instance that schedules the step.
	private static WorkflowOutboundMessage LimitStep(
		string name,
		WorkflowStepLimit? limit = null,
		WorkflowStepPriority priority = WorkflowStepPriority.Normal,
		string? fairnessKey = null) => new()
		{
			TargetInstanceId = string.Empty,
			Payload = StepPayload(name),
			Limit = limit,
			Priority = priority,
			FairnessKey = fairnessKey,
		};

	private static CreateWorkflowRequest BuildCreateRequest(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = "ConformanceTestWorkflow",
		Version = "1.0",
		StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
		DedupeStatuses = [],
	};

	/// <summary>Creates instances and claims their start messages, so that each can checkpoint steps.</summary>
	private async Task<List<Writer>> OpenWritersAsync(int count)
	{
		Dictionary<string, (string ExecutionId, DateTime ExecutionCreatedAt)> created = [];
		for (int index = 0; index < count; index++)
		{
			(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
			created.Add(instanceId, (executionId, executionCreatedAt));
		}

		List<Writer> writers = [];
		while (writers.Count < count)
		{
			// Completed steps leave responses behind, so other instances may be claimed first; they are left leased.
			WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.NotNull(claim);
			if (created.TryGetValue(claim.InstanceId, out (string ExecutionId, DateTime ExecutionCreatedAt) execution))
			{
				writers.Add(new Writer(claim.InstanceId, execution.ExecutionId, execution.ExecutionCreatedAt, claim));
			}
		}

		return writers;
	}

	/// <summary>Checkpoints a writer's claim into the given steps.</summary>
	private Task ScheduleAsync(Writer writer, params WorkflowOutboundMessage[] steps)
		=> Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				writer.InstanceId, writer.ExecutionId, writer.ExecutionCreatedAt, writer.Claim.LockToken,
				consumedMessageIds: [.. writer.Claim.Messages.Select(message => message.MessageId)],
				stepMessages: [.. steps.Select(step => step with { TargetInstanceId = writer.InstanceId })]),
			TestContext.Current.CancellationToken);

	/// <summary>Queues one step of a new instance.</summary>
	private async Task<Writer> ScheduleStepAsync(WorkflowOutboundMessage step)
	{
		Writer writer = (await OpenWritersAsync(1).ConfigureAwait(false))[0];
		await ScheduleAsync(writer, step).ConfigureAwait(false);
		return writer;
	}

	private async Task TerminateAsync(Writer writer)
	{
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = writer.InstanceId, Payload = """{"eventType":"ExecutionTerminated"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(claim);
		Assert.Equal(writer.InstanceId, claim.InstanceId);
		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(
				writer.InstanceId, writer.ExecutionId, writer.ExecutionCreatedAt, claim.LockToken,
				consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
				status: WorkflowStatus.Terminated),
			TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private Task<StepClaim?> TryClaimAsync()
		=> Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

	/// <summary>Claims every step that is claimable now, and completes none.</summary>
	private async Task<IReadOnlyList<StepClaim>> ClaimAllStepsAsync()
	{
		List<StepClaim> claims = [];
		while (await TryClaimAsync().ConfigureAwait(false) is StepClaim claim)
		{
			claims.Add(claim);
		}

		return claims;
	}

	private Task CompleteAsync(StepClaim claim)
		=> Store.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = claim.MessageId,
				LockToken = claim.LockToken,
				Response = new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = """{"eventType":"StepCompleted"}""" },
			},
			TestContext.Current.CancellationToken);

	private async Task<string?> ReadFairnessKeyAsync(string instanceId)
	{
		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		return state.FairnessKey;
	}

	private static StepClaim FindStep(IReadOnlyList<StepClaim> claims, string name)
		=> Assert.Single(claims, claim => claim.Payload == StepPayload(name));

	// The claims are exactly the named steps, in whatever order they came.
	private static void AssertSteps(IReadOnlyList<StepClaim> claims, params string[] names)
		=> Assert.Equal(
			names.Select(StepPayload).Order(StringComparer.Ordinal),
			claims.Select(claim => claim.Payload).Order(StringComparer.Ordinal));

	private sealed record Writer(string InstanceId, string ExecutionId, DateTime ExecutionCreatedAt, WorkflowClaim Claim);
}
