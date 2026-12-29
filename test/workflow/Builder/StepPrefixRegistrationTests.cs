// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Proves what a builder refuses to register: a blank prefix, a prefix that overlaps the engine's global steps, a prefix
/// registered twice, and an exact step under a published step name, keyed or not. A builder that does not override the
/// new members refuses them as unsupported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepPrefixRegistrationTests
{
	[Fact]
	public void BuilderWithoutItsOwnMembers_RefusesPrefixesAndSourcesAsUnsupported()
	{
		IWorkflowWorkerBuilder builder = new ForwardingNothingBuilder();

		Assert.Throws<NotSupportedException>(() => builder.AddStepPrefix("Tools/", static (_, _) => new NoopStep()));
		Assert.Throws<NotSupportedException>(() => builder.AddStepCatalogSource(static (_, _) => null!));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddStepPrefix_BlankPrefix_IsRefused(string prefix)
	{
		IWorkflowWorkerBuilder builder = new WorkflowWorkerBuilder(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.AddStepPrefix(prefix, static (_, _) => new NoopStep()));
	}

	[Theory]
	[InlineData("$global/")]
	[InlineData("$global/Ha")]
	[InlineData("$GLOBAL/")]
	[InlineData("$glob")]
	[InlineData("$")]
	public void AddStepPrefix_PrefixThatOverlapsTheGlobalSteps_IsRefused(string prefix)
	{
		IWorkflowWorkerBuilder builder = new WorkflowWorkerBuilder(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.AddStepPrefix(prefix, static (_, _) => new NoopStep()));
	}

	[Fact]
	public void AddStepPrefix_SamePrefixTwice_IsRefused()
	{
		IWorkflowWorkerBuilder builder = new WorkflowWorkerBuilder(new ServiceCollection());
		builder.AddStepPrefix("Tools/", static (_, _) => new NoopStep());

		Assert.Throws<InvalidOperationException>(() => builder.AddStepPrefix("Tools/", static (_, _) => new NoopStep()));
	}

	[Theory]
	[InlineData("RestPublished/")]
	[InlineData("orders/RestPublished/")]
	public void AddStepPrefix_PublishedPrefix_IsAccepted(string prefix)
	{
		IWorkflowWorkerBuilder builder = new WorkflowWorkerBuilder(new ServiceCollection());

		Assert.Same(builder, builder.AddStepPrefix(prefix, static (_, _) => new NoopStep()));
	}

	[Theory]
	[InlineData("RestPublished/crm/get")]
	[InlineData("orders/RestPublished/crm/get")]
	public void AddStep_ExactPublishedName_IsRefused(string name)
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.AddStep(static _ => new NoopStep(), name, "V1"));
		Assert.Throws<ArgumentException>(() => builder.AddStep(static _ => new NoopStep(), name, "V1", "Contoso.Steps"));
	}

	[Theory]
	[InlineData("RestPublished/crm/get")]
	[InlineData("orders/RestPublished/crm/get")]
	public void WorkerAddStep_ExactPublishedName_IsRefused(string name)
	{
		using WorkflowWorker worker = new(
			static catalog => new WorkflowDispatcher("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog),
			static catalog => new StepDispatcher("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog));
		InstanceFactory<StepDefinition> step = new(name, "V1", static _ => new NoopStep());

		Assert.Throws<ArgumentException>(() => worker.AddStep(step));
		Assert.Throws<ArgumentException>(() => worker.AddSteps(step));
	}

	private sealed class NoopStep : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => Task.FromResult<string?>(null);
	}

	/// <summary>A builder written before the prefix and source members existed.</summary>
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
