// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// A worker builder that keeps the names that were registered with it.
/// </summary>
internal sealed class RecordingWorkerBuilder : IWorkflowWorkerBuilder
{
	/// <summary>Gets the names and versions of the registered workflows.</summary>
	public List<(string Name, string Version)> Workflows { get; } = [];

	/// <summary>Gets what creates each registered workflow, by its name.</summary>
	public Dictionary<string, Func<IServiceProvider, WorkflowDefinition>> Definitions { get; } = [];

	/// <summary>Gets the names and versions of the registered steps.</summary>
	public List<(string Name, string Version)> Steps { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = new ServiceCollection();

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		Workflows.Add((name, version));
		Definitions[name] = factory;
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		Steps.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner) =>
		AddStep(factory, name, version);

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
