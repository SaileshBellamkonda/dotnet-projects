// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Steps;

/// <summary>
/// An <see cref="IWorkflowWorkerBuilder"/> that records every step registration instead of building a <c>WorkflowWorker</c>, so a test
/// can read the names and versions a registration extension chose.
/// </summary>
/// <remarks>
/// <c>AddAnnotatedStepsFromInterface</c> only ever calls <see cref="AddStep"/> on the builder it is given, so running the real
/// registration extension against this builder captures the exact name-and-version-to-factory mapping a host gets. The builder
/// is given the service collection the registration should write to, so the dependency-injection side can be inspected as well.
/// </remarks>
/// <param name="services">The service collection the registration under test writes to.</param>
internal sealed class RecordingStepWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>Gets the step factories registered so far, keyed by (name, version).</summary>
	/// <value>The recorded step factories.</value>
	public Dictionary<(string Name, string Version), Func<IServiceProvider, StepDefinition>> Steps { get; } = [];

	/// <summary>Gets the workflow factories registered so far, keyed by (name, version).</summary>
	/// <value>The recorded workflow factories.</value>
	public Dictionary<(string Name, string Version), Func<IServiceProvider, WorkflowDefinition>> Workflows { get; } = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		Workflows[(name, version)] = factory;
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		Steps[(name, version)] = factory;
		return this;
	}

	/// <inheritdoc/>
	/// <remarks>A no-op: the ticket-dedup registrations use no durable entities.</remarks>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: the registrations under test add no middleware.</remarks>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: the registrations under test add no middleware.</remarks>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: the registrations under test add no middleware.</remarks>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
