// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Accumulates workflow/step registrations and dispatch middleware, built into a <see cref="WorkflowWorker"/> by
/// <c>AddWorkflowWorker</c>.
/// </summary>
/// <remarks>
/// A builder rather than direct calls on the worker because registration happens while the service collection is
/// still being configured, and the worker cannot be constructed until the store it runs against can be resolved.
/// </remarks>
public interface IWorkflowWorkerBuilder
{
	/// <summary>
	/// Gets the service collection this builder configures.
	/// </summary>
	IServiceCollection Services { get; }

	/// <summary>
	/// Registers a workflow under the given name and version, resolved from a scoped
	/// <see cref="IServiceProvider"/> at dispatch time.
	/// </summary>
	/// <param name="factory">Resolves or constructs the workflow instance from a scoped <see cref="IServiceProvider"/>.</param>
	/// <param name="name">The name to register the workflow under.</param>
	/// <param name="version">The version to register the workflow under.</param>
	/// <returns>This builder, for chaining.</returns>
	IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version);

	/// <summary>
	/// Registers a step under the given name and version, resolved from a scoped <see cref="IServiceProvider"/>
	/// at dispatch time.
	/// </summary>
	/// <param name="factory">Resolves or constructs the step instance from a scoped <see cref="IServiceProvider"/>.</param>
	/// <param name="name">The name to register the step under.</param>
	/// <param name="version">The version to register the step under.</param>
	/// <returns>This builder, for chaining.</returns>
	IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version);

	/// <summary>
	/// Registers a step under the given name and version on behalf of a named owner, so that a second registration of the same name and version, made by this owner or by another, is refused at this call
	/// with both owners named, instead of when the worker is built and without a name.
	/// </summary>
	/// <param name="factory">Resolves or constructs the step instance from a scoped <see cref="IServiceProvider"/>.</param>
	/// <param name="name">The name to register the step under.</param>
	/// <param name="version">The version to register the step under.</param>
	/// <param name="owner">The owner of the registration: the name of the package that registers the step, which a message about a clash shows. Not blank.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// <para>
	/// The default implementation checks <paramref name="owner"/> and registers exactly as the overload without an owner does, so an implementation that only records or forwards registrations keeps working without
	/// change; <see cref="WorkflowWorkerBuilder"/> overrides it to remember the owner of each name and version.
	/// </para>
	/// <para>
	/// A registration made without an owner is not refused for repeating another registration made without an owner: only a repeat in which at least one side names an owner is refused at the call. A builder that does not override this member ignores the owner and reports a clash only when its own catalogue is built.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		return AddStep(factory, name, version);
	}

	/// <summary>
	/// Registers a workflow for every name that starts with a prefix and has no registration of its own name and version.
	/// </summary>
	/// <param name="prefix">The prefix of the workflow names, compared ordinally.</param>
	/// <param name="factory">Resolves or constructs the workflow from a scoped <see cref="IServiceProvider"/> and the service key of the worker, which is <see langword="null"/> for an unkeyed one.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="prefix"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="prefix"/> is blank.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the prefix was registered before.</exception>
	/// <exception cref="NotSupportedException">Thrown when the builder does not register prefixes.</exception>
	/// <remarks>
	/// <para>
	/// A registration of the exact name and version wins over a prefix, and the longest matching prefix wins over a shorter one. The prefix applies to every version. The workflow reads which name and version it was
	/// started with from <see cref="WorkflowRunContext.Name"/> and <see cref="WorkflowRunContext.Version"/>. Since a name is free text of the caller, the worker measures and traces such a run under the prefix.
	/// A prefix is not published to the worker registry.
	/// </para>
	/// <para>
	/// A worker of the same task hub that lacks the prefix cannot run such an instance: the work item is delivered again and the instance is failed after the worker's maximum of delivery attempts.
	/// Upgrade every worker of a hub before starting workflows that only a prefix answers.
	/// </para>
	/// <para>
	/// The default implementation throws, so a builder that only records or forwards registrations keeps compiling.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder AddWorkflowPrefix(string prefix, Func<IServiceProvider, string?, WorkflowDefinition> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
		ArgumentNullException.ThrowIfNull(factory);
		throw new NotSupportedException($"{GetType().Name} does not register workflows by a name prefix.");
	}

	/// <summary>
	/// Registers a step for every name that starts with a prefix and has no registration of its own name and version.
	/// </summary>
	/// <param name="prefix">The prefix of the step names, compared ordinally.</param>
	/// <param name="factory">Resolves or constructs the step from a scoped <see cref="IServiceProvider"/> and the service key of the worker, which is <see langword="null"/> for an unkeyed one.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="prefix"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="prefix"/> is blank, or overlaps the names the engine reserves for its global steps.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the prefix was registered before.</exception>
	/// <exception cref="NotSupportedException">Thrown when the builder does not register prefixes.</exception>
	/// <remarks>
	/// <para>
	/// A registration of the exact name and version wins over a prefix, and the longest matching prefix wins over a shorter one. The prefix applies to every version. The step reads which name and version it was
	/// scheduled with from <see cref="StepRunContext.StepName"/> and <see cref="StepRunContext.StepVersion"/>. Since a scheduled name is free text of the caller, the engine measures and traces such a step under
	/// the prefix.
	/// </para>
	/// <para>
	/// The default implementation throws, so a builder that only records or forwards registrations keeps compiling.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder AddStepPrefix(string prefix, Func<IServiceProvider, string?, StepDefinition> factory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
		ArgumentNullException.ThrowIfNull(factory);
		throw new NotSupportedException($"{GetType().Name} does not register steps by a name prefix.");
	}

	/// <summary>
	/// Registers a source of further steps to publish to the worker registry, read again at each heartbeat.
	/// </summary>
	/// <param name="factory">Resolves or constructs the source from a scoped <see cref="IServiceProvider"/> and the service key of the worker, which is <see langword="null"/> for an unkeyed one. It is called each time the source is read.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">Thrown when the builder does not register catalogue sources.</exception>
	/// <remarks>
	/// The default implementation throws, so a builder that only records or forwards registrations keeps compiling.
	/// </remarks>
	IWorkflowWorkerBuilder AddStepCatalogSource(Func<IServiceProvider, string?, IWorkflowStepCatalogSource> factory)
	{
		ArgumentNullException.ThrowIfNull(factory);
		throw new NotSupportedException($"{GetType().Name} does not register step catalogue sources.");
	}

	/// <summary>
	/// Declares a step limit, which the worker stores when it starts unless the task hub already has a limit of this name.
	/// </summary>
	/// <param name="definition">The limit; its name identifies it.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <see cref="WorkflowLimitDefinition.Validate"/> refuses the definition.</exception>
	/// <exception cref="NotSupportedException">Thrown when the builder does not declare limits.</exception>
	/// <remarks>
	/// <para>
	/// A stored limit is never replaced, so a value an operator changed stays. The last declaration of a name stands. The
	/// worker fails to start when its store does not implement <see cref="IWorkflowLimitStore"/>.
	/// </para>
	/// <para>
	/// The default implementation throws, so a builder that only records or forwards registrations keeps compiling.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder AddWorkflowLimit(WorkflowLimitDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(definition);
		throw new NotSupportedException($"{GetType().Name} does not declare step limits.");
	}

	/// <summary>
	/// Declares the fairness settings of the task hub and the configuration of single fairness keys, which the worker
	/// stores when it starts where nothing is stored yet.
	/// </summary>
	/// <param name="settings">The settings of the hub.</param>
	/// <param name="keys">The weight and cap of single keys.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/>, <paramref name="keys"/> or one of the keys is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings or a key are invalid.</exception>
	/// <exception cref="NotSupportedException">Thrown when the builder does not declare fairness.</exception>
	/// <remarks>
	/// <para>
	/// Stored settings and configured keys are never replaced. The last declaration of the settings, and of each key,
	/// stands. The worker fails to start when its store does not implement <see cref="IWorkflowLimitStore"/>.
	/// </para>
	/// <para>
	/// The default implementation throws, so a builder that only records or forwards registrations keeps compiling.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder AddWorkflowFairness(WorkflowFairnessSettings settings, params IReadOnlyList<WorkflowFairnessKey> keys)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(keys);
		throw new NotSupportedException($"{GetType().Name} does not declare fairness.");
	}

	/// <summary>
	/// Registers a durable entity under the given name, resolved from a scoped <see cref="IServiceProvider"/> at
	/// dispatch time.
	/// </summary>
	/// <param name="factory">Resolves or constructs the entity instance from a scoped <see cref="IServiceProvider"/>.</param>
	/// <param name="name">The name to register the entity under — the <c>name</c> of <c>@name@key</c>.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// <strong>No version parameter, unlike its two neighbours.</strong> An entity's address is <c>@name@key</c>
	/// and has nowhere to carry one, so a version could only ever be a registration nothing resolves against.
	/// <para>
	/// The name is explicit rather than defaulted from the CLR type, because an entity's wire name is half of
	/// every address anyone has ever signalled it at: defaulting it would turn a class rename or a namespace move
	/// into a silent addressing change, and every existing entity would become unreachable with no compiler error
	/// and no failing call.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name);

	/// <summary>
	/// Describes a registered workflow or entity for the worker registry: the input schema published for it replaces
	/// whatever would be derived from the registration.
	/// </summary>
	/// <param name="descriptor">
	/// What is described, by kind, name and version, and what is published about it. A member left <see langword="null"/>
	/// keeps what is derived or what the annotation says.
	/// </param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// <para>
	/// An input schema is derived for an annotated workflow built on <c>WorkflowBase</c> while the default payload
	/// serializer is in use. A described input schema replaces it, with the connection marks as the description states
	/// them; without one, the derived schema and what was found about its marks stand. An output schema is published only
	/// as described. A label or description that is not given is taken from <c>[Workflow]</c>. A second description of a
	/// definition replaces the first. The order of this call and of the registration does not matter. A description of
	/// nothing registered is refused when the worker is built.
	/// </para>
	/// <para>
	/// The default implementation checks <paramref name="descriptor"/> and ignores it, so a builder that publishes
	/// nothing keeps working without change.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder DescribeDefinition(WorkflowDefinitionDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		return this;
	}

	/// <summary>
	/// Describes a registered step for the worker registry: what is published for it replaces whatever would be
	/// derived from the registration.
	/// </summary>
	/// <param name="descriptor">The step, by name and version, and what is published about it.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// <para>
	/// Needed only where nothing can be derived, such as for a step built on <see cref="StepDefinition"/> directly. The
	/// order of this call and of the registration does not matter, and a description of a step that is not registered is
	/// refused when the worker is built.
	/// </para>
	/// <para>
	/// The default implementation checks <paramref name="descriptor"/> and ignores it, so a builder that publishes
	/// nothing keeps working without change.
	/// </para>
	/// </remarks>
	IWorkflowWorkerBuilder DescribeStep(WorkflowStepDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		return this;
	}

	/// <summary>
	/// Adds a middleware to the workflow dispatch pipeline, run inside the per-work-item dependency-injection
	/// scope.
	/// </summary>
	/// <param name="middleware">The middleware delegate.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// The engine creates and disposes the scope itself, one per dispatched batch, and resolves the workflow
	/// inside it — so a middleware needing scoped services receives a live provider rather than having to create
	/// its own scope. Read it with
	/// <c>context.GetProperty&lt;IServiceProvider&gt;()</c> — <see langword="null"/> when no scope factory was
	/// configured for this worker, since there is then no scope to resolve one from.
	/// </remarks>
	IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware);

	/// <summary>
	/// Adds a middleware to the step dispatch pipeline, run inside the per-work-item dependency-injection scope.
	/// </summary>
	/// <param name="middleware">The middleware delegate.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// The engine creates and disposes one scope per claimed step, resolving the step implementation inside it.
	/// Read the scoped provider with <c>context.GetProperty&lt;IServiceProvider&gt;()</c> — <see langword="null"/>
	/// when no scope factory was configured for this worker, since there is then no scope to resolve one from.
	/// </remarks>
	IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware);

	/// <summary>
	/// Adds a middleware to the entity dispatch pipeline, run inside the per-batch dependency-injection scope.
	/// </summary>
	/// <param name="middleware">The middleware delegate.</param>
	/// <returns>This builder, for chaining.</returns>
	/// <remarks>
	/// Unlike the workflow and step pipelines, one run wraps a whole claimed batch — every operation an entity's
	/// claim delivered, not one invocation. The engine creates and disposes one scope per batch, resolving the
	/// entity implementation inside it. Read the scoped provider with
	/// <c>context.GetProperty&lt;IServiceProvider&gt;()</c> — <see langword="null"/> when no scope factory was
	/// configured for this worker. The batch's entity name and key are read with
	/// <c>context.GetProperty&lt;string&gt;(EntityDispatcher.ENTITY_NAME_PROPERTY)</c>/
	/// <c>ENTITY_KEY_PROPERTY</c> — named keys, not type-keyed, since both are plain <see cref="string"/> values
	/// (see <see cref="EntityDispatcher.ENTITY_NAME_PROPERTY"/>'s own remarks). A component that never calls its
	/// continuation leaves the batch unchanged: it still commits, with no operation applied.
	/// </remarks>
	IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware);
}
