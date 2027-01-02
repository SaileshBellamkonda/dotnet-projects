// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <content>A run name is text of the caller, so a workflow resolved by a prefix is measured under the prefix.</content>
public sealed partial class EngineMetricsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ManyRunsUnderOneWorkflowPrefix_ShareOneWorkflowNameTag()
	{
		const string PREFIX = "Definition/";
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.WorkflowPrefix");
		using MeasurementRecorder recorder = new(meter);
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<WorkflowDefinition>(PREFIX, null, static _ => new PrefixedWorkflow()));

		Queue<WorkflowWorkItem> items = new(Enumerable.Range(0, 3).Select(static index => PrefixedRun(PREFIX + "op" + index.ToString(CultureInfo.InvariantCulture), index)));
		int checkpoints = 0;
		TaskCompletionSource all = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) =>
			{
				lock (items)
				{
					return Task.FromResult(items.TryDequeue(out WorkflowWorkItem? next) ? next : null);
				}
			},
			_ =>
			{
				if (Interlocked.Increment(ref checkpoints) == 3)
				{
					all.SetResult();
				}

				return Task.CompletedTask;
			},
			catalog)
		{
			Meter = meter,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		await all.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: false, cancellationToken).ConfigureAwait(true);

		Assert.Equal(3, recorder.Values("workflow.engine.turn.count").Count);
		Assert.Equal(3, recorder.Values("workflow.engine.turn.count", (EngineMetrics.WORKFLOW_NAME_TAG, PREFIX)).Count);
		Assert.Equal(3, recorder.Values("workflow.engine.turn.duration", (EngineMetrics.WORKFLOW_NAME_TAG, PREFIX)).Count);
	}

	private static WorkflowWorkItem PrefixedRun(string name, int index)
	{
		WorkflowInstanceId instance = new() { InstanceId = "prefixed-" + index.ToString(CultureInfo.InvariantCulture), ExecutionId = "e-1" };
		return new WorkflowWorkItem
		{
			InstanceId = instance.InstanceId,
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = name, Instance = instance }, Instance = instance }],
		};
	}

	private sealed class PrefixedWorkflow : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => Task.FromResult<string?>(null);
	}
}
