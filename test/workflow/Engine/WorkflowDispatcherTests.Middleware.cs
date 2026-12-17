// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcherTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareWrapsTheWorkflowBody_AndObservesTheDefinitionAndReplayState()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		bool ranBeforeBody = false;
		bool sawActionsAfterBody = false;
		WorkflowDefinition? observedDefinition = null;
		WorkflowReplayState? observedState = null;

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use(async (context, next) =>
		{
			observedDefinition = context.GetProperty<WorkflowDefinition>();
			observedState = context.GetProperty<WorkflowReplayState>();
			ranBeforeBody = context.GetProperty<IReadOnlyList<WorkflowAction>>() is null;

			await next().ConfigureAwait(false);

			// The terminal stage stashes the actions, so they are only visible on the way back out.
			sawActionsAfterBody = context.GetProperty<IReadOnlyList<WorkflowAction>>() is not null;
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(ranBeforeBody);
		Assert.True(sawActionsAfterBody);
		Assert.Same(definition, observedDefinition);
		Assert.NotNull(observedState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_WithScopeFactory_ExposesScopedProviderToMiddleware()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

		IServiceProvider? observed = null;
		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition))
		{
			ServiceScopeFactory = provider.GetRequiredService<IServiceScopeFactory>(),
		};
		dispatcher.Use((context, next) =>
		{
			observed = context.GetProperty<IServiceProvider>();
			return next();
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.NotNull(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_WithoutScopeFactory_LeavesProviderUnset()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));

		bool middlewareRan = false;
		IServiceProvider? observed = null;
		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use((context, next) =>
		{
			middlewareRan = true;
			observed = context.GetProperty<IServiceProvider>();
			return next();
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(middlewareRan);
		Assert.Null(observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_ChainedContinueAsNew_InvokesMiddlewareOncePerGeneration_NotOncePerBatch()
	{
		// The batch still checkpoints exactly once, but a continue-as-new runs a genuinely new
		// generation with its own definition instance and replay state. Middleware that ran only once per batch
		// would under-report every generation after the first.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("carried-input");
			}

			return Task.FromResult<string?>("done");
		});

		int middlewareInvocations = 0;
		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use(async (_, next) =>
		{
			Interlocked.Increment(ref middlewareInvocations);
			await next().ConfigureAwait(false);
		});

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		_ = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Single(recorder.Requests);
		Assert.Equal(2, middlewareInvocations);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Use_MiddlewareShortCircuits_WorkflowBodyNeverRuns_ButTheBatchStillCheckpoints()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool bodyRan = false;
		ScriptedWorkflowDefinition definition = new((_, _) =>
		{
			bodyRan = true;
			return Task.FromResult<string?>("done");
		});

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")), recorder.Handle, CatalogFor(definition));
		dispatcher.Use((_, _) => Task.CompletedTask);

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.False(bodyRan);

		// No actions, so no completion is invented for a turn that never happened — but the batch is still
		// checkpointed, so its messages are consumed exactly once rather than redelivered forever.
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Null(request.NewExecution);
	}
}
