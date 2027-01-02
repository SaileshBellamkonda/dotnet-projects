// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Proves what a builder does with a workflow prefix: a builder that does not override the member refuses it as
/// unsupported, and the worker builder refuses a blank prefix and a prefix registered twice, as it does for step
/// prefixes, and publishes no prefix to the worker registry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPrefixRegistrationTests
{
	private static readonly TimeSpan _publishTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	public void BuilderWithoutItsOwnMember_RefusesAWorkflowPrefixAsUnsupported()
	{
		IWorkflowWorkerBuilder builder = new ForwardingNothingBuilder();

		Assert.Throws<NotSupportedException>(() => builder.AddWorkflowPrefix("Definition/", static (_, _) => new NoopWorkflow()));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddWorkflowPrefix_BlankPrefix_IsRefused(string prefix)
	{
		IWorkflowWorkerBuilder builder = new WorkflowWorkerBuilder(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.AddWorkflowPrefix(prefix, static (_, _) => new NoopWorkflow()));
	}

	[Fact]
	public void AddWorkflowPrefix_SamePrefixTwice_IsRefused()
	{
		IWorkflowWorkerBuilder builder = new WorkflowWorkerBuilder(new ServiceCollection());

		Assert.Same(builder, builder.AddWorkflowPrefix("Definition/", static (_, _) => new NoopWorkflow()));
		Assert.Throws<InvalidOperationException>(() => builder.AddWorkflowPrefix("Definition/", static (_, _) => new NoopWorkflow()));
	}

	// A prefix names no workflow, so the registry has nothing to list for it.
	[Fact]
	public async Task StartedWorker_PublishesItsWorkflowsAndNoPrefix()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ServiceCollection services = [];
		services.AddLogging();
		services.AddInMemoryWorkflowStore(static store => store.HubName = "prefix-registry");
		services.AddWorkflowWorker(static builder => builder
			.AddWorkflow(static _ => new NoopWorkflow(), "Listed", "V1")
			.AddWorkflowPrefix("Definition/", static (_, _) => new NoopWorkflow()));
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)provider.GetRequiredService<IWorkflowStore>();
			await worker.StartAsync(ct).ConfigureAwait(true);

			// The worker publishes in the background, so the list is read until the worker is on it.
			IReadOnlyList<WorkflowWorkerInfo> workers = [];
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
			limit.CancelAfter(_publishTimeout);
			while (workers.Count == 0)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token).ConfigureAwait(true);
				workers = await registry.ListWorkersAsync(limit.Token).ConfigureAwait(true) ?? [];
			}

			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

			WorkflowDefinitionDescriptor definition = Assert.Single(Assert.Single(workers).Definitions);
			Assert.Equal("Listed", definition.Name);
		}
	}

	private sealed class NoopWorkflow : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => Task.FromResult<string?>(null);
	}

	/// <summary>A builder written before the prefix member existed.</summary>
	private sealed class ForwardingNothingBuilder : IWorkflowWorkerBuilder
	{
		public IServiceCollection Services { get; } = new ServiceCollection();

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version) => this;

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version) => this;

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
	}
}
