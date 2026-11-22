// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// An <see cref="IWorkflowWorkerBuilder"/> that records the name and version of every workflow and step registered with it, instead of building a worker.
/// </summary>
/// <remarks>
/// <see cref="WorkflowWorkerRegistrationExtensions.AddAnnotatedStepsFromInterface(IWorkflowWorkerBuilder, Type, string?)"/> only calls <see cref="AddStep"/> on the builder it is given, so
/// running the registration of the steps against this builder captures the exact names and versions that a production worker registers.
/// </remarks>
/// <param name="services">The service collection the builder reports as its own.</param>
internal sealed class RecordingStepWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>Gets the name and version of every step registered so far.</summary>
	public List<(string Name, string Version)> Steps { get; } = [];

	/// <summary>Gets the name and version of every workflow registered so far.</summary>
	public List<(string Name, string Version)> Workflows { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		Workflows.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		Steps.Add((name, version));
		return this;
	}

	/// <inheritdoc/>
	/// <remarks>A no-op: the steps register no durable entity.</remarks>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: nothing here dispatches.</remarks>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: nothing here dispatches.</remarks>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: nothing here dispatches.</remarks>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
