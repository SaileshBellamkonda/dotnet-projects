// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowWorkerTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseStepMiddleware_ReachesTheStepDispatcherInRegistrationOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		List<string> order = [];

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) =>
		{
			order.Add("step");
			return Task.FromResult(input);
		})));

		using WorkflowWorker worker = new(IdleWorkflowDispatcher, _ => IdleStepDispatcher(catalog));
		worker.UseStepMiddleware(async (_, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		worker.UseStepMiddleware(async (_, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await worker.StartAsync(ct).ConfigureAwait(true);
		WorkflowEvent response = await worker.CurrentStepDispatcher!.DispatchAsync(StepWorkItem("Echo"), ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.IsType<StepCompletedRecord>(response);
		Assert.Equal(["before-1", "before-2", "step", "after-2", "after-1"], order);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseWorkflowMiddleware_ReachesTheWorkflowDispatcherInRegistrationOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		List<string> order = [];

		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("Alpha", null, _ => new ScriptedWorkflow((_, _) =>
		{
			order.Add("body");
			return Task.FromResult<string?>("done");
		})));

		TaskCompletionSource checkpointed = new();
		using WorkflowWorker worker = new(
			_ => new WorkflowDispatcher(
				"workflows",
				FetchOnce(NewInstanceWorkItem("i-1", "e-1", "Alpha")),
				_ => { checkpointed.TrySetResult(); return Task.CompletedTask; },
				catalog),
			IdleStepDispatcher);

		worker.UseWorkflowMiddleware(async (_, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		worker.UseWorkflowMiddleware(async (_, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await worker.StartAsync(ct).ConfigureAwait(true);
		await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		// The checkpoint happens after the pipeline has fully unwound, so every entry is recorded by now.
		Assert.Equal(["before-1", "before-2", "body", "after-2", "after-1"], order);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseEntityMiddleware_ReachesTheEntityDispatcherInRegistrationOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		List<string> order = [];

		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", null, _ => new NoOpEntity()));

		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		using WorkflowWorker worker = new(
			IdleWorkflowDispatcher,
			IdleStepDispatcher,
			c => new EntityDispatcher(
				"entities",
				FetchOnce(EntityWorkItem("@counter@k")),
				request => { checkpointed.TrySetResult(request); return Task.CompletedTask; },
				c));

		// BuildEntityDispatcher's own "no registrations means no dispatcher" rule applies regardless of the
		// custom factory above - without this, the worker never calls it at all.
		worker.AddEntity(Entity("counter"));

		worker.UseEntityMiddleware(async (_, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		worker.UseEntityMiddleware(async (_, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await worker.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.Equal(["before-1", "before-2", "after-2", "after-1"], order);
	}
}
