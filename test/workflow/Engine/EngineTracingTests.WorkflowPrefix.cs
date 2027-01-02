// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <content>A run name is text of the caller, so neither the span name nor the name attribute of a run resolved by a prefix holds it.</content>
public sealed partial class EngineTracingTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowTurn_ResolvedByAPrefix_IsNamedAndTaggedByThePrefix()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using ActivitySource source = new("EngineTracingTests.WorkflowPrefix");
		using SpanRecorder recorder = new(source);
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<WorkflowDefinition>("Definition/", null, static _ => new PrefixedTracedWorkflow()));

		WorkflowInstanceId instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };
		WorkflowWorkItem? workItem = new()
		{
			InstanceId = instance.InstanceId,
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "Definition/unmistakable", Instance = instance }, Instance = instance }],
		};
		TaskCompletionSource checkpointed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult<WorkflowWorkItem?>(Interlocked.Exchange(ref workItem, null)),
			_ =>
			{
				checkpointed.TrySetResult();
				return Task.CompletedTask;
			},
			catalog)
		{
			ActivitySource = source,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		await checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: false, cancellationToken).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal("workflow:Definition/", span.OperationName);
		Assert.Equal("Definition/", span.GetTagItem(EngineMetrics.WORKFLOW_NAME_TAG));
		Assert.DoesNotContain(span.TagObjects, static tag => tag.Value?.ToString()?.Contains("unmistakable", StringComparison.Ordinal) == true);
	}

	private sealed class PrefixedTracedWorkflow : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => Task.FromResult<string?>(null);
	}
}
