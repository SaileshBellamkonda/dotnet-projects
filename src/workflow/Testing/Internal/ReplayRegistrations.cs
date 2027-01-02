// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing.Internal;

/// <summary>Keeps the workflows of a registration. Steps, step prefixes, catalogue sources and entities are accepted, and their factories never run.</summary>
/// <param name="services">The services the registration adds to.</param>
internal sealed class ReplayRegistrations(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>Gets the registered workflows, resolved by name and version as a worker resolves them.</summary>
	internal RegisteredInstanceCatalog<WorkflowDefinition> Workflows { get; } = new();

	public IServiceCollection Services { get; } = services;

	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		ArgumentNullException.ThrowIfNull(factory);
		Workflows.Add(new InstanceFactory<WorkflowDefinition>(name, version, provider => factory(provider!)));
		return this;
	}

	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version) => this;

	public IWorkflowWorkerBuilder AddStepPrefix(string prefix, Func<IServiceProvider, string?, StepDefinition> factory) => this;

	public IWorkflowWorkerBuilder AddStepCatalogSource(Func<IServiceProvider, string?, IWorkflowStepCatalogSource> factory) => this;

	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	// Middleware runs around dispatch, and a replay dispatches nothing.
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
