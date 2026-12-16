// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowReplayExecutorTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSubWorkflowsAwaitedWithWhenAll_ScheduleBothInOneTurn()
	{
		// Task.WhenAll must observe both CreateSubWorkflow calls before suspending -- neither await inside
		// Task.WhenAll's argument list may block scheduling the one after it, or a fan-out of sibling sub-workflows
		// would serialize one turn at a time instead of starting together.
		WorkflowReplayState state = StartedState();
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.CreateSubWorkflow<string>("ChildA", null, null, null);
			Task<string> b = context.CreateSubWorkflow<string>("ChildB", null, null, null);
			string[] results = await Task.WhenAll(a, b).ConfigureAwait(true);
			return string.Join(",", results);
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		Assert.Equal(2, actions.Count);
		CreateSubWorkflowAction first = Assert.IsType<CreateSubWorkflowAction>(actions[0]);
		CreateSubWorkflowAction second = Assert.IsType<CreateSubWorkflowAction>(actions[1]);
		Assert.Equal("ChildA", first.Name);
		Assert.Equal("ChildB", second.Name);
		Assert.NotEqual(first.InstanceId, second.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSubWorkflowsAwaitedWithWhenAll_JoinsBothResultsInOrderOnceHistoryHasBothCompletions()
	{
		WorkflowReplayState state = StartedState(
			new SubWorkflowCreatedRecord { EventId = 0, Name = "ChildA" },
			new SubWorkflowCreatedRecord { EventId = 1, Name = "ChildB" },
			new SubWorkflowCompletedRecord { EventId = 2, TaskScheduledId = 1, Result = "\"b-result\"" },
			new SubWorkflowCompletedRecord { EventId = 3, TaskScheduledId = 0, Result = "\"a-result\"" });

		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> a = context.CreateSubWorkflow<string>("ChildA", null, null, null);
			Task<string> b = context.CreateSubWorkflow<string>("ChildB", null, null, null);
			string[] results = await Task.WhenAll(a, b).ConfigureAwait(true);
			return string.Join(",", results);
		});

		WorkflowReplayExecutor executor = new(state, definition);

		IReadOnlyList<WorkflowAction> actions = executor.Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		// Task.WhenAll preserves the caller's own array order (a, b) regardless of which child's completion the
		// history lists first -- the out-of-order completions above (b's before a's) prove that.
		Assert.Equal("a-result,b-result", completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithNoInstanceId_AutoGeneratesFromExecutionId()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null);

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.Equal("golden-execution:0", action.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateSubWorkflow_WithNoInstanceIdAndNoExecutionId_ThrowsInvalidOperationException()
	{
		ReplayWorkflowRunContext context = new(
			new WorkflowInstanceId { InstanceId = "parent" },
			new JsonPayloadSerializer());

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => context.CreateSubWorkflow<string>("Child", null, null, null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithoutOptions_AsksForAHiddenInstance()
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null);

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.True(action.IsHidden);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CreateSubWorkflow_WithOptions_AsksForTheVisibilityTheyState(bool isHidden)
	{
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		_ = context.CreateSubWorkflow<string>("Child", null, null, null, new SubWorkflowOptions { IsHidden = isHidden });

		CreateSubWorkflowAction action = Assert.IsType<CreateSubWorkflowAction>(Assert.Single(context.PendingActions));
		Assert.Equal(isHidden, action.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_TwoSubWorkflowsInOneTurn_KeepTheirOwnVisibility()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> visible = context.CreateSubWorkflow<string>("Visible", null, null, null, new SubWorkflowOptions { IsHidden = false });
			Task<string> hidden = context.CreateSubWorkflow<string>("Hidden", null, null, null);
			await Task.WhenAll(visible, hidden).ConfigureAwait(true);
			return "unreached";
		});

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(StartedState(), definition).Execute();

		Assert.Equal(
			[("Visible", false), ("Hidden", true)],
			actions.Cast<CreateSubWorkflowAction>().Select(action => (action.Name, action.IsHidden)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ReplayedSubWorkflowRecordedWithoutTheFlag_Completes()
	{
		// The record says visible, as one written before the flag existed does; the call now asks for hidden.
		WorkflowReplayState state = StartedState(
			new SubWorkflowCreatedRecord { EventId = 0, Name = "Child" },
			new SubWorkflowCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "\"child-result\"" });
		ScriptedWorkflowDefinition definition = new(async (context, _) => await context.CreateSubWorkflow<string>("Child", null, null, null).ConfigureAwait(true));

		IReadOnlyList<WorkflowAction> actions = new WorkflowReplayExecutor(state, definition).Execute();

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
	}
}
