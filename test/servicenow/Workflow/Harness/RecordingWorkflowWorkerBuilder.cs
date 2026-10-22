// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Harness;

/// <summary>
/// An <see cref="IWorkflowWorkerBuilder"/> that records every workflow/step registration into a dictionary
/// instead of building a real <c>WorkflowWorker</c>.
/// </summary>
/// <remarks>
/// <see cref="Builder.WorkflowWorkerBuilderExtensions.AddAnnotatedWorkflowsFrom"/> and
/// <see cref="WorkflowWorkerRegistrationExtensions.AddAnnotatedStepsFromInterface(IWorkflowWorkerBuilder, Type, string?)"/>
/// only ever call <see cref="AddWorkflow"/>/<see cref="AddStep"/> on the builder they are given — never anything
/// worker-specific — so running the real <c>AddITSMTicketDedupWorkflow()</c> extension method against this recording
/// builder captures the exact same name/version-to-type mapping production hosting uses, with no separate
/// hand-maintained catalog to drift out of sync.
/// </remarks>
internal sealed class RecordingWorkflowWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>Gets the workflow factories registered so far, keyed by (name, version).</summary>
	public Dictionary<(string Name, string Version), Func<IServiceProvider, WorkflowDefinition>> Workflows { get; } = [];

	/// <summary>Gets the step factories registered so far, keyed by (name, version).</summary>
	public Dictionary<(string Name, string Version), Func<IServiceProvider, StepDefinition>> Steps { get; } = [];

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
	/// <remarks>A no-op: none of the ticket-dedup workflows use durable entities.</remarks>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: the harness dispatches steps and workflows directly, with no middleware pipeline.</remarks>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: the harness dispatches steps and workflows directly, with no middleware pipeline.</remarks>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

	/// <inheritdoc/>
	/// <remarks>A no-op: the harness dispatches steps and workflows directly, with no middleware pipeline.</remarks>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
}
