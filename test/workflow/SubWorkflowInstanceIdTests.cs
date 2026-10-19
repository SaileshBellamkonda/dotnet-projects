// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

namespace GoldBull.Workflow;

/// <summary>
/// Proves that the ids a workflow sends to -- a child workflow's, an event's target and an entity call or lock target -- are
/// checked against the instance id rule inside the workflow, before any action is recorded.
/// </summary>
/// <remarks>
/// The checks run in orchestration code, so each one must throw the same <see cref="ArgumentException"/> on every replay and
/// must run before a pending action or an open task exists. The child id that counts is the effective one: the
/// <c>:attempt-N</c> suffix of <see cref="WorkflowRunContextExtensions.CreateRetryableSubWorkflowAsync{TResult}(WorkflowRunContext, string, string?, string?, object?, StepRetryPolicy)"/>
/// lengthens the id the caller chose, and an id the caller made from a parent id and a GUID can pass 255 characters.
/// </remarks>
public sealed class SubWorkflowInstanceIdTests
{
	private const string PARENT_INSTANCE = "inst-1";
	private const string PARENT_EXECUTION = "exec-1";

	private static readonly StepRetryPolicy _twoAttempts = new(TimeSpan.FromSeconds(1), maxAttempts: 2);

	[Theory]
	[InlineData("a/b")]
	[InlineData("a b")]
	[InlineData("x.y")]
	[InlineData("a%b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_AnExplicitIdBreakingTheRule_ThrowsBeforeAnActionIsRecorded(string instanceId)
	{
		ReplayWorkflowRunContext context = NewContext();

		ArgumentException thrown = await ThrowsPromptlyAsync(
			() => context.CreateSubWorkflow<string>("Child", null, instanceId, null)).ConfigureAwait(true);

		Assert.Equal("instanceId", thrown.ParamName);
		Assert.DoesNotContain(instanceId, thrown.Message, StringComparison.Ordinal);
		Assert.Empty(context.PendingActions);
		Assert.False(context.HasOpenTasks);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_AnExplicitIdOver255Characters_ThrowsBeforeAnActionIsRecorded()
	{
		ReplayWorkflowRunContext context = NewContext();

		ArgumentException thrown = await ThrowsPromptlyAsync(
			() => context.CreateSubWorkflow<string>("Child", null, new string('c', InstanceIdRule.MAXIMUM_LENGTH + 1), null)).ConfigureAwait(true);

		Assert.Equal("instanceId", thrown.ParamName);
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_ABadId_TakesNoTaskIdSoTheNextCallGetsTheSameOne()
	{
		ReplayWorkflowRunContext context = NewContext();

		await ThrowsPromptlyAsync(() => context.CreateSubWorkflow<string>("Child", null, "a/b", null)).ConfigureAwait(true);
		_ = context.CreateSubWorkflow<string>("Child", null, "good-child", null);

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.Equal(0, action.Id);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(InstanceIdRule.MAXIMUM_LENGTH)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_AnExplicitIdAtTheLimits_IsRecordedUnchanged(int length)
	{
		ReplayWorkflowRunContext context = NewContext();
		string instanceId = new('c', length);

		_ = context.CreateSubWorkflow<string>("Child", null, instanceId, null);

		Assert.Equal(instanceId, Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions)).InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_AGuidIdAndAParentIdPlusGuid_AreRecordedUnchanged()
	{
		ReplayWorkflowRunContext context = NewContext();
		string guidId = Guid.NewGuid().ToString("N");
		string parentAndGuid = $"{new string('p', 200)}_{Guid.NewGuid():N}";

		_ = context.CreateSubWorkflow<string>("Child", null, guidId, null);
		_ = context.CreateSubWorkflow<string>("Child", null, parentAndGuid, null);

		Assert.Equal([guidId, parentAndGuid], context.PendingActions.OfType<CreateSubWorkflowAction>().Select(action => action.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_AParentIdPlusGuidPast255Characters_ThrowsBeforeAnActionIsRecorded()
	{
		ReplayWorkflowRunContext context = NewContext();
		string parentAndGuid = $"{new string('p', 230)}_{Guid.NewGuid():N}";

		ArgumentException thrown = await ThrowsPromptlyAsync(
			() => context.CreateSubWorkflow<string>("Child", null, parentAndGuid, null)).ConfigureAwait(true);

		Assert.Equal("instanceId", thrown.ParamName);
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithNoIdOrABlankOne_RecordsTheGeneratedChildId()
	{
		ReplayWorkflowRunContext context = NewContext();

		_ = context.CreateSubWorkflow<string>("Child", null, null, null);
		_ = context.CreateSubWorkflow<string>("Child", null, " ", null);

		Assert.Equal(
			[$"{PARENT_EXECUTION}:0", $"{PARENT_EXECUTION}:1"],
			context.PendingActions.OfType<CreateSubWorkflowAction>().Select(action => action.InstanceId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_AGeneratedIdFromAGuidExecutionId_PassesTheRule()
	{
		ReplayWorkflowRunContext context = new(
			new WorkflowInstanceId { InstanceId = PARENT_INSTANCE, ExecutionId = Guid.NewGuid().ToString("N") },
			new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null);

		string generated = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions)).InstanceId!;
		Assert.True(InstanceIdRule.TryValidate(generated, "instanceId", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_ABadExplicitId_FaultsTheParentAndCreatesNoChild()
	{
		ScriptedWorkflowDefinition definition = new((context, _) => context.CreateSubWorkflow<string?>("Child", null, "a/b", null));

		WorkflowCheckpointRequest request = await DispatchAsync(NewInstanceWorkItem(), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(request.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, completed.Status);
		Assert.True(completed.FailureDetails!.IsCausedBy<ArgumentException>());
		Assert.Empty(request.WorkflowMessages);
		Assert.DoesNotContain(request.ReplayState.NewEvents, recorded => recorded is SubWorkflowCreatedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_A250CharacterId_PassesAttemptOneAndFailsAttemptTwoWithTheSuffix()
	{
		string instanceId = new('c', 250);
		ScriptedWorkflowDefinition definition = new((context, _) => context.CreateRetryableSubWorkflowAsync<string>("Child", null, instanceId, null, _twoAttempts));

		WorkflowCheckpointRequest first = await DispatchAsync(NewInstanceWorkItem(), definition).ConfigureAwait(true);
		Assert.Equal(instanceId, Assert.Single(first.WorkflowMessages).Instance.InstanceId);

		WorkflowCheckpointRequest waiting = await DispatchAsync(NextTurn(first, ChildFailed(0)), definition).ConfigureAwait(true);
		Assert.Empty(waiting.WorkflowMessages);
		WorkflowCheckpointRequest second = await DispatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completed = Assert.Single(second.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, completed.Status);
		Assert.True(completed.FailureDetails!.IsCausedBy<ArgumentException>());
		Assert.Empty(second.WorkflowMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateRetryableSubWorkflowAsync_A246CharacterId_StillFitsWithTheAttemptTwoSuffix()
	{
		string instanceId = new('c', InstanceIdRule.MAXIMUM_LENGTH - ":attempt-2".Length);
		ScriptedWorkflowDefinition definition = new((context, _) => context.CreateRetryableSubWorkflowAsync<string>("Child", null, instanceId, null, _twoAttempts));

		WorkflowCheckpointRequest first = await DispatchAsync(NewInstanceWorkItem(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest waiting = await DispatchAsync(NextTurn(first, ChildFailed(0)), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest second = await DispatchAsync(NextTurn(waiting, [.. waiting.TimerMessages]), definition).ConfigureAwait(true);

		Assert.Equal($"{instanceId}:attempt-2", Assert.Single(second.WorkflowMessages).Instance.InstanceId);
	}

	[Theory]
	[InlineData("x.y")]
	[InlineData("a/b")]
	[InlineData("a b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SendEvent_ToATargetBreakingTheRule_ThrowsBeforeAnActionIsRecorded(string target)
	{
		ReplayWorkflowRunContext context = NewContext();

		ArgumentException thrown = Assert.Throws<ArgumentException>(() => context.SendEvent(target, "go", null));

		Assert.Equal("instanceId", thrown.ParamName);
		Assert.Empty(context.PendingActions);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SendEvent_ToAValidTarget_IsRecorded()
	{
		ReplayWorkflowRunContext context = NewContext();

		context.SendEvent("target-1:a@b_c", "go", null);

		Assert.Equal("target-1:a@b_c", Assert.IsType<SendEventAction>(Assert.Single(context.PendingActions)).InstanceId);
	}

	[Theory]
	[InlineData("@a b@k")]
	[InlineData("@counter@a/b")]
	[InlineData("@counter@key.with.dots")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CallEntity_ToATargetBreakingTheRule_ThrowsBeforeAnActionIsRecorded(string target)
	{
		ReplayWorkflowRunContext context = NewContext();

		ArgumentException thrown = await ThrowsPromptlyAsync(
			() => context.CallEntity<string>(target, "add", null)).ConfigureAwait(true);
		ArgumentException serialized = await ThrowsPromptlyAsync(
			() => context.CallEntitySerialized(target, "add", null)).ConfigureAwait(true);

		Assert.Equal("instanceId", thrown.ParamName);
		Assert.Equal("instanceId", serialized.ParamName);
		Assert.Empty(context.PendingActions);
		Assert.False(context.HasOpenTasks);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CallEntity_ToAValidTarget_IsRecorded()
	{
		ReplayWorkflowRunContext context = NewContext();

		_ = context.CallEntity<string>("@counter@key-1:a_b@c", "add", null);

		Assert.Equal("@counter@key-1:a_b@c", Assert.IsType<CallEntityAction>(Assert.Single(context.PendingActions)).InstanceId);
	}

	[Theory]
	[InlineData("@counter@a", "@counter@b/c")]
	[InlineData("@counter@a", "@a b@k")]
	[InlineData("@counter@a", "plain")]
	[InlineData("@counter@a", "@@k")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_AnyIdBreakingTheRuleOrTheEntityForm_ThrowsBeforeAnActionIsRecorded(string valid, string invalid)
	{
		ReplayWorkflowRunContext context = NewContext();

		ArgumentException thrown = await ThrowsPromptlyAsync(
			() => context.LockEntities([valid, invalid])).ConfigureAwait(true);

		Assert.Equal("instanceIds", thrown.ParamName);
		Assert.Empty(context.PendingActions);
		Assert.False(context.HasOpenTasks);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockEntities_ARuleBreakingId_NeverEchoesTheValue()
	{
		ReplayWorkflowRunContext context = NewContext();

		ArgumentException thrown = await ThrowsPromptlyAsync(
			() => context.LockEntities(["@counter@a/secret"])).ConfigureAwait(true);

		Assert.DoesNotContain("secret", thrown.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LockEntities_ValidEntityIds_AreRecordedInCanonicalOrder()
	{
		ReplayWorkflowRunContext context = NewContext();

		_ = context.LockEntities(["@counter@b", "@counter@a"]);

		Assert.Equal(["@counter@a", "@counter@b"], Assert.IsType<LockEntitiesAction>(Assert.Single(context.PendingActions)).InstanceIds);
	}

	/// <summary>Awaits a call that must throw <see cref="ArgumentException"/> at once, so a call that instead parks forever fails the test rather than hanging it.</summary>
	private static async Task<ArgumentException> ThrowsPromptlyAsync(Func<Task> call)
		=> await Assert.ThrowsAsync<ArgumentException>(() => call().WaitAsync(TimeSpan.FromSeconds(5))).ConfigureAwait(true);

	private static ReplayWorkflowRunContext NewContext()
		=> new(new WorkflowInstanceId { InstanceId = PARENT_INSTANCE, ExecutionId = PARENT_EXECUTION }, new JsonPayloadSerializer());

	private static WorkflowMessage ChildFailed(int taskId)
		=> new()
		{
			Event = new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = taskId, Reason = "boom" },
			Instance = new WorkflowInstanceId { InstanceId = PARENT_INSTANCE, ExecutionId = PARENT_EXECUTION },
		};

	private static WorkflowWorkItem NewInstanceWorkItem()
	{
		WorkflowInstanceId instance = new() { InstanceId = PARENT_INSTANCE, ExecutionId = PARENT_EXECUTION };
		return new WorkflowWorkItem
		{
			InstanceId = PARENT_INSTANCE,
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance }, Instance = instance }],
		};
	}

	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest previous, params WorkflowMessage[] messages)
		=> new()
		{
			InstanceId = PARENT_INSTANCE,
			ReplayState = new WorkflowReplayState(previous.NewExecution?.SeedState.Events ?? previous.ReplayState.Events),
			NewMessages = [.. messages],
		};

	private static async Task<WorkflowCheckpointRequest> DispatchAsync(WorkflowWorkItem workItem, WorkflowDefinition definition)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		int served = 0;

		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog);

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
		return result;
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
