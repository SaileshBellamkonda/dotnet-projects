// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// An <see cref="IWorkflowWorkerBuilder"/> that records the steps that are registered on it, with the owner of each, instead of building a worker.
/// </summary>
/// <remarks>
/// It overrides the overload of <c>AddStep</c> that takes an owner, which the interface only declares by default, so a test can tell the owner that a satellite registered with. Everything else the satellite does goes to the service collection.
/// </remarks>
/// <param name="services">The service collection that the builder reports as its own.</param>
internal sealed class RecordingWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>Gets the name, version and owner of every step registered with an owner, in order.</summary>
	public List<(string Name, string Version, string Owner)> OwnedSteps { get; } = [];

	/// <summary>Gets the factory of every step registered with an owner, by name and version: what the engine builds the step with when it runs it.</summary>
	public Dictionary<(string Name, string Version), Func<IServiceProvider, StepDefinition>> Factories { get; } = [];

	/// <summary>Gets the name and version of every step registered without an owner, in order.</summary>
	public List<(string Name, string Version)> UnownedSteps { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		UnownedSteps.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner)
	{
		OwnedSteps.Add((name, version, owner));
		Factories[(name, version)] = factory;
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
