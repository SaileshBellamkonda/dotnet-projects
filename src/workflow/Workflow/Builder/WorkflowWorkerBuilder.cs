// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Default <see cref="IWorkflowWorkerBuilder"/> implementation, materialized into a <see cref="WorkflowWorker"/>
/// by <see cref="Build"/>.
/// </summary>
/// <param name="services">The service collection this builder configures.</param>
public sealed class WorkflowWorkerBuilder(IServiceCollection services) : IWorkflowWorkerBuilder
{
	/// <summary>
	/// Workflow registrations accumulated via <see cref="AddWorkflow"/>.
	/// </summary>
	private readonly List<(string Name, string Version, Func<IServiceProvider, WorkflowDefinition> Factory)> _workflows = [];

	/// <summary>
	/// Step registrations accumulated via <see cref="AddStep(Func{IServiceProvider, StepDefinition}, string, string)"/> and <see cref="AddStep(Func{IServiceProvider, StepDefinition}, string, string, string)"/>.
	/// </summary>
	private readonly List<(string Name, string Version, Func<IServiceProvider, StepDefinition> Factory)> _steps = [];

	/// <summary>
	/// The owner of each step name and version registered so far, or <see langword="null"/> for a registration made without one; compared ordinally, as <see cref="RegisteredInstanceCatalog{T}"/> compares them.
	/// </summary>
	private readonly Dictionary<(string Name, string Version), string?> _stepOwners = [];

	/// <summary>
	/// Entity registrations accumulated via <see cref="AddEntity"/>. Carry no version by design — an entity's
	/// <c>@name@key</c> address has nowhere to put one.
	/// </summary>
	private readonly List<(string Name, Func<IServiceProvider, EntityDefinition> Factory)> _entities = [];

	/// <summary>
	/// The input type of each annotated workflow that has one, from which its input schema is derived.
	/// </summary>
	private readonly Dictionary<(string Name, string Version), Type> _workflowInputTypes = [];

	/// <summary>
	/// Descriptions accumulated via <see cref="DescribeDefinition"/>.
	/// </summary>
	private readonly List<WorkflowDefinitionDescriptor> _descriptors = [];

	/// <summary>
	/// Workflow dispatch middleware delegates accumulated via <see cref="AddWorkflowDispatcherMiddleware"/>.
	/// </summary>
	private readonly List<Func<DispatchContext, Func<Task>, Task>> _workflowMiddlewares = [];

	/// <summary>
	/// Step dispatch middleware delegates accumulated via <see cref="AddStepDispatcherMiddleware"/>.
	/// </summary>
	private readonly List<Func<DispatchContext, Func<Task>, Task>> _stepMiddlewares = [];

	/// <summary>
	/// Entity dispatch middleware delegates accumulated via <see cref="AddEntityDispatcherMiddleware"/>.
	/// </summary>
	private readonly List<Func<DispatchContext, Func<Task>, Task>> _entityMiddlewares = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version)
	{
		ArgumentNullException.ThrowIfNull(factory);
		_workflows.Add((name, version, factory));
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ClaimStep(name, version, owner: null);
		_steps.Add((name, version, factory));
		return this;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="factory"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is blank.</exception>
	/// <exception cref="InvalidOperationException">A step with the same name and version was registered before, by an owner or without one; the message names both, and nothing is registered.</exception>
	public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version, string owner)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ClaimStep(name, version, owner);
		_steps.Add((name, version, factory));
		return this;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="factory"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank or breaks <see cref="InstanceIdRule"/> for an entity name, so that no entity id could hold it.</exception>
	public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (!InstanceIdRule.TryValidateEntityName(name, nameof(name), out string? reason))
		{
			throw new ArgumentException(reason, nameof(name));
		}

		_entities.Add((name, factory));
		return this;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name is blank, the kind unknown, or the input schema not one the worker registry keeps.</exception>
	public IWorkflowWorkerBuilder DescribeDefinition(WorkflowDefinitionDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentException.ThrowIfNullOrWhiteSpace(descriptor.Name, nameof(descriptor));

		if (!Enum.IsDefined(descriptor.Kind))
		{
			throw new ArgumentException($"'{descriptor.Kind}' is not a kind of definition.", nameof(descriptor));
		}

		if (descriptor.InputSchema is { } schema && !WorkflowWorkerRegistryLimits.IsValidInputSchema(schema))
		{
			throw new ArgumentException(
				$"The input schema of '{descriptor.Name}' is not a JSON Schema document of at most {WorkflowWorkerRegistryLimits.MAX_INPUT_SCHEMA_BYTES} bytes.",
				nameof(descriptor));
		}

		_descriptors.Add(descriptor);
		return this;
	}

	/// <summary>Remembers what an annotated workflow reads its input as.</summary>
	/// <param name="name">The registered name.</param>
	/// <param name="version">The registered version.</param>
	/// <param name="inputType">The input type.</param>
	internal void RecordWorkflowInput(string name, string version, Type inputType)
		=> _workflowInputTypes[(name, version)] = inputType;

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_workflowMiddlewares.Add(middleware);
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_stepMiddlewares.Add(middleware);
		return this;
	}

	/// <inheritdoc/>
	public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_entityMiddlewares.Add(middleware);
		return this;
	}

	/// <summary>
	/// Remembers the owner of a step name and version, or refuses the registration when the name and version were registered before and at least one of the two registrations names an owner.
	/// </summary>
	/// <param name="name">The registered name.</param>
	/// <param name="version">The registered version.</param>
	/// <param name="owner">The owner of the registration, or <see langword="null"/> when it was made without one.</param>
	/// <exception cref="InvalidOperationException">The name and version were registered before and one of the two registrations names an owner.</exception>
	/// <remarks>
	/// Two registrations without an owner are left to <see cref="RegisteredInstanceCatalog{T}"/>, which refuses them when the worker is built, as it always did. The first registration of a name and version keeps its
	/// place when a later one is refused, so a further clash is still reported against the first.
	/// </remarks>
	private void ClaimStep(string name, string version, string? owner)
	{
		// Refused here, at the registration, so the failure names the caller's own line.
		if (WorkflowGlobalSteps.IsReserved(name))
		{
			throw new ArgumentException(
				$"The step '{name}' cannot be registered: names that start with '{WorkflowGlobalSteps.PREFIX}' are reserved for the engine's global steps.",
				nameof(name));
		}

		if (_stepOwners.TryGetValue((name, version), out string? first))
		{
			if (first is not null || owner is not null)
			{
				throw new InvalidOperationException(
					$"The step '{name}' (version '{version}') is registered twice: by {Describe(first)} and by {Describe(owner)}. Rename one of them, or register only one.");
			}

			return;
		}

		_stepOwners.Add((name, version), owner);
	}

	private static string Describe(string? owner) => owner is null ? "a registration that named no package" : $"the package '{owner}'";

	/// <summary>
	/// Builds a <see cref="WorkflowWorker"/> from every registration accumulated so far.
	/// </summary>
	/// <param name="provider">The root service provider, used to resolve the registered <see cref="IWorkflowStore"/> and as the fallback for any registration created outside a scope.</param>
	/// <param name="serviceKey">
	/// When set, the <see cref="IWorkflowStore"/> this worker dispatches against is resolved as a keyed service
	/// under this key instead of the ordinary non-keyed registration — the worker-side counterpart to
	/// <c>AddWorkflowClient</c>'s own <c>serviceKey</c> parameter, for a multi-hub host running one worker per hub.
	/// </param>
	/// <returns>A <see cref="WorkflowWorker"/> ready to be started.</returns>
	/// <remarks>
	/// <para>
	/// Dependency-injection scoping needs no middleware of its own here. The engine creates one
	/// <see cref="IServiceScope"/> per dispatched batch (and one per step work item), resolves the instance inside
	/// it, and disposes it once the body has run, so the scope reaches beyond any single middleware call.
	/// </para>
	/// <para>
	/// Each factory receives the scoped provider the engine supplies, falling back to <paramref name="provider"/>
	/// when there is none. The fallback is unreachable while <see cref="WorkflowWorker.ServiceScopeFactory"/> is
	/// set below, and exists so a registration cannot silently receive a null provider if that ever changes.
	/// </para>
	/// <para>
	/// Tuning is read from the named <see cref="WorkflowWorkerOptions"/> registered under this worker's own
	/// <paramref name="serviceKey"/> (or <see cref="Options.DefaultName"/> when unkeyed) — see
	/// <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/> for where that registration and its
	/// validation are set up.
	/// </para>
	/// </remarks>
	internal WorkflowWorker Build(IServiceProvider provider, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(provider);

		IWorkflowStore store = string.IsNullOrWhiteSpace(serviceKey)
			? provider.GetRequiredService<IWorkflowStore>()
			: provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey);
		ILoggerFactory? loggerFactory = provider.GetService<ILoggerFactory>();
		WorkflowWorkerOptions options = provider.GetRequiredService<IOptionsMonitor<WorkflowWorkerOptions>>()
			.Get(serviceKey ?? Options.DefaultName);

		ILogger logger = loggerFactory?.CreateLogger<WorkflowWorker>() ?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
		IPayloadSerializer serializer = provider.GetService<IPayloadSerializer>() ?? JsonPayloadSerializer.Default;

		WorkflowWorker worker = new(store)
		{
			ServiceScopeFactory = provider.GetRequiredService<IServiceScopeFactory>(),
			Logger = logger,

			// Same two-argument acquisition every metered component in the solution uses, so the engine's
			// instruments land on the same versioned sub-meter as everything else on GoldBull.Core.
			Meter = provider.GetService<IMeterFactory>()?.Create(WorkflowEngineMeter.Instance.Name, "V1") ?? WorkflowEngineMeter.Instance,

			// A host that registers its own IPayloadSerializer gets it applied to every user payload: the workflow,
			// step and entity dispatchers, the base classes and MethodStep. It deliberately does NOT reach history
			// events or message envelopes (WorkflowStoreBinding always uses JsonPayloadSerializer.Default), so a
			// custom payload format cannot change what the store holds. A keyed worker shares this non-keyed one.
			PayloadSerializer = serializer,

			PublishRegistry = options.PublishRegistry,
			HeartbeatInterval = options.HeartbeatInterval,
			WorkerId = options.WorkerId ?? WorkflowWorker.NewWorkerId(),
			InputSchemas = BuildInputSchemas(serializer, options.PublishRegistry, logger),

			MaxConcurrentWorkflows = options.MaxConcurrentWorkflows,
			MaxConcurrentSteps = options.MaxConcurrentSteps,
			MaxConcurrentEntities = options.MaxConcurrentEntities,
			WorkflowDispatcherCount = options.WorkflowDispatcherCount,
			StepDispatcherCount = options.StepDispatcherCount,
			EntityDispatcherCount = options.EntityDispatcherCount,
			GracefulStopTimeout = options.GracefulStopTimeout,
			MinRenewalInterval = options.MinRenewalInterval,
			MaxRenewalInterval = options.MaxRenewalInterval,
			RenewalSafetyMargin = options.RenewalSafetyMargin,
			MaxDeliveryAttempts = options.MaxDeliveryAttempts,
			MaxBackoff = options.MaxBackoff,
			RetryDelayBase = options.RetryDelayBase,
			RetryDelayMax = options.RetryDelayMax,
			CollectInstanceCountMetrics = options.CollectInstanceCountMetrics,
			InstanceCountRefreshInterval = options.InstanceCountRefreshInterval,
			CaptureLogs = options.CaptureLogs,
			MaxLogEntryBytes = options.MaxLogEntryBytes,
			MaxLogEntriesPerExecution = options.MaxLogEntriesPerExecution,
		};

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _workflowMiddlewares)
		{
			worker.UseWorkflowMiddleware(middleware);
		}

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _stepMiddlewares)
		{
			worker.UseStepMiddleware(middleware);
		}

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _entityMiddlewares)
		{
			worker.UseEntityMiddleware(middleware);
		}

		worker.AddWorkflows([.. _workflows.Select(registration =>
			new InstanceFactory<WorkflowDefinition>(registration.Name, registration.Version, scoped => registration.Factory(scoped ?? provider)))]);

		worker.AddSteps([.. _steps.Select(registration =>
			new InstanceFactory<StepDefinition>(registration.Name, registration.Version, scoped => registration.Factory(scoped ?? provider)))]);

		// Registered with a null version, the only form the entity dispatcher ever resolves against: it parses a
		// name out of the instance id and has no second component to look one up by.
		worker.AddEntities([.. _entities.Select(registration =>
			new InstanceFactory<EntityDefinition>(registration.Name, version: null, scoped => registration.Factory(scoped ?? provider)))]);

		return worker;
	}

	/// <summary>Works out the input schema published for each registration: the described ones, and else the derived ones.</summary>
	/// <param name="serializer">The worker's payload serializer.</param>
	/// <param name="derive">Whether anything is published, so that deriving is worth doing.</param>
	/// <param name="logger">Where a type no schema can be derived from is reported.</param>
	/// <returns>The schemas, keyed by what they describe, the version empty for an unversioned registration.</returns>
	/// <exception cref="InvalidOperationException">A description names nothing registered.</exception>
	private Dictionary<(WorkflowDefinitionKind Kind, string Name, string Version), string?> BuildInputSchemas(IPayloadSerializer serializer, bool derive, ILogger logger)
	{
		Dictionary<(WorkflowDefinitionKind Kind, string Name, string Version), string?> schemas = [];

		// Only the default serializer's reading of a type is known; another one may spell the same type differently.
		if (derive && serializer is JsonPayloadSerializer)
		{
			foreach (((string name, string version), Type inputType) in _workflowInputTypes)
			{
				schemas[(WorkflowDefinitionKind.Workflow, name, version)] = WorkflowInputSchema.TryDerive(inputType, logger);
			}
		}

		foreach (WorkflowDefinitionDescriptor descriptor in _descriptors)
		{
			string version = descriptor.Kind == WorkflowDefinitionKind.Entity ? string.Empty : descriptor.Version ?? string.Empty;
			bool isRegistered = descriptor.Kind == WorkflowDefinitionKind.Entity
				? _entities.Exists(entity => string.Equals(entity.Name, descriptor.Name, StringComparison.Ordinal))
				: _workflows.Exists(workflow => string.Equals(workflow.Name, descriptor.Name, StringComparison.Ordinal)
					&& string.Equals(workflow.Version ?? string.Empty, version, StringComparison.Ordinal));

			if (!isRegistered)
			{
				throw new InvalidOperationException(
					$"A description names the {descriptor.Kind} '{descriptor.Name}' (version '{version}'), which is not registered on this worker.");
			}

			schemas[(descriptor.Kind, descriptor.Name, version)] = descriptor.InputSchema;
		}

		return schemas;
	}
}
