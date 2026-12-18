// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowWorker
{
	/// <summary>Builds the workflow dispatcher over a store, wiring every delegate the binding supplies.</summary>
	/// <remarks>
	/// The backoff hooks are wired deliberately, not incidentally: the pump defaults them to no delay, so a
	/// dispatcher built without them turns a store outage into a hot loop against the failing store.
	/// </remarks>
	private WorkflowDispatcher BuildStoreWorkflowDispatcher(IWorkflowStore store, RegisteredInstanceCatalog<WorkflowDefinition> catalog)
	{
		WorkflowStoreBinding binding = NewBinding(store);

		return new WorkflowDispatcher("workflows", binding.FetchWorkflowAsync, request => binding.CheckpointAsync(request), catalog)
		{
			MaxConcurrentWorkItems = MaxConcurrentWorkflows,
			SupportsApprovals = store is IWorkflowApprovalStore,
			LogWriter = GetLogWriter(),
			DispatcherCount = WorkflowDispatcherCount,
			RenewWorkItem = binding.RenewWorkflowAsync,
			AbandonWorkItem = binding.AbandonWorkflowAsync,
			ReleaseWorkItem = binding.ReleaseWorkflowAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			ServiceScopeFactory = ServiceScopeFactory,
			PayloadSerializer = PayloadSerializer,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
			ActivitySource = ActivitySource,
			GracefulStopTimeout = GracefulStopTimeout,
			MinRenewalInterval = MinRenewalInterval,
			MaxRenewalInterval = MaxRenewalInterval,
			RenewalSafetyMargin = RenewalSafetyMargin,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			MaxBackoff = MaxBackoff,
		};
	}

	/// <summary>Builds the step dispatcher over a store, wiring every delegate the binding supplies.</summary>
	private StepDispatcher BuildStoreStepDispatcher(IWorkflowStore store, RegisteredInstanceCatalog<StepDefinition> catalog)
	{
		WorkflowStoreBinding binding = NewBinding(store);

		return new StepDispatcher("steps", binding.FetchStepAsync, (item, response) => binding.RespondToStepAsync(item, response), catalog)
		{
			MaxConcurrentWorkItems = MaxConcurrentSteps,
			LogWriter = GetLogWriter(),
			DispatcherCount = StepDispatcherCount,
			RenewWorkItem = binding.RenewStepAsync,
			AbandonWorkItem = binding.AbandonStepAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			ServiceScopeFactory = ServiceScopeFactory,
			PayloadSerializer = PayloadSerializer,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
			ActivitySource = ActivitySource,
			GracefulStopTimeout = GracefulStopTimeout,
			MinRenewalInterval = MinRenewalInterval,
			MaxRenewalInterval = MaxRenewalInterval,
			RenewalSafetyMargin = RenewalSafetyMargin,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			MaxBackoff = MaxBackoff,
		};
	}

	/// <summary>Builds the entity dispatcher over a store, claiming from the entity pool rather than the workflow one.</summary>
	/// <remarks>
	/// <see cref="WorkflowStoreBinding.WorkItemKind"/> is the whole difference from the workflow dispatcher's
	/// binding, and it matters: the two pools are disjoint, so a binding left at the default would claim
	/// ordinary workflow instances and hand them to entity code that cannot run them.
	/// </remarks>
	private EntityDispatcher BuildStoreEntityDispatcher(IWorkflowStore store, RegisteredInstanceCatalog<EntityDefinition> catalog)
	{
		WorkflowStoreBinding binding = NewBinding(store, WorkflowWorkItemKind.Entity);

		return new EntityDispatcher("entities", binding.FetchWorkflowAsync, request => binding.CheckpointAsync(request), catalog)
		{
			MaxConcurrentWorkItems = MaxConcurrentEntities,
			DispatcherCount = EntityDispatcherCount,
			RenewWorkItem = binding.RenewWorkflowAsync,
			AbandonWorkItem = binding.AbandonWorkflowAsync,
			ReleaseWorkItem = binding.ReleaseWorkflowAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			ServiceScopeFactory = ServiceScopeFactory,
			PayloadSerializer = PayloadSerializer,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
			ActivitySource = ActivitySource,
			GracefulStopTimeout = GracefulStopTimeout,
			MinRenewalInterval = MinRenewalInterval,
			MaxRenewalInterval = MaxRenewalInterval,
			RenewalSafetyMargin = RenewalSafetyMargin,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			MaxBackoff = MaxBackoff,
		};
	}

	private WorkflowStoreBinding NewBinding(IWorkflowStore store, WorkflowWorkItemKind workItemKind = WorkflowWorkItemKind.Workflow) => new(store)
	{
		TimeProvider = TimeProvider,
		WorkItemKind = workItemKind,
		MaxDeliveryAttempts = MaxDeliveryAttempts,
		RetryDelayBase = RetryDelayBase,
		RetryDelayMax = RetryDelayMax,
		Logger = Logger,
		Meter = Meter,
	};

	/// <summary>Strips the version from an entity registration, so a caller cannot register one that can never resolve.</summary>
	/// <remarks>
	/// An entity is addressed as <c>@name@key</c>, which carries no version, so the dispatcher always resolves
	/// with a <see langword="null"/> version. A registration made under a non-empty version would sit in the
	/// catalog looking correct and never match anything, a silent misconfiguration rather than a rejected call,
	/// which is why it is normalized rather than validated.
	/// </remarks>
	private static InstanceFactory<EntityDefinition> Unversioned(InstanceFactory<EntityDefinition> registration)
		=> string.IsNullOrEmpty(registration.Version)
			? registration
			: new InstanceFactory<EntityDefinition>(registration.Name, version: null, registration.Create);

	private WorkflowDispatcher BuildWorkflowDispatcher()
	{
		WorkflowDispatcher dispatcher = _createWorkflowDispatcher(_workflows)
			?? throw new InvalidOperationException("The workflow dispatcher factory returned null.");

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _workflowMiddleware)
		{
			dispatcher.Use(middleware);
		}

		return dispatcher;
	}

	private StepDispatcher BuildStepDispatcher()
	{
		StepDispatcher dispatcher = _createStepDispatcher(_steps)
			?? throw new InvalidOperationException("The step dispatcher factory returned null.");

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _stepMiddleware)
		{
			dispatcher.Use(middleware);
		}

		return dispatcher;
	}

	/// <summary>Builds the entity dispatcher, or returns <see langword="null"/> when this worker should not run one.</summary>
	/// <remarks>
	/// <strong>No registrations means no dispatcher.</strong> A running entity dispatcher with an empty catalog
	/// could only ever claim entity work it cannot resolve, and every such claim is consumed and parked, so a
	/// worker that merely forgot to register its entities would silently discard their signals instead of
	/// leaving them queued for a worker that does have them.
	/// </remarks>
	private EntityDispatcher? BuildEntityDispatcher()
	{
		if (_createEntityDispatcher is null || _entityRegistrationCount == 0)
		{
			return null;
		}

		EntityDispatcher dispatcher = _createEntityDispatcher(_entities)
			?? throw new InvalidOperationException("The entity dispatcher factory returned null.");

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _entityMiddleware)
		{
			dispatcher.Use(middleware);
		}

		return dispatcher;
	}

	/// <summary>Stops a dispatcher while unwinding a failed start, without letting a secondary failure mask the original one.</summary>
	private async Task StopQuietlyAsync(StepDispatcher dispatcher)
	{
		try
		{
			await dispatcher.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerDispatcherStopFailedDuringUnwind(Logger, "step", exception);
		}
	}

	/// <summary>Stops the workflow dispatcher while unwinding a failed start.</summary>
	private async Task StopQuietlyAsync(WorkflowDispatcher dispatcher)
	{
		try
		{
			await dispatcher.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerDispatcherStopFailedDuringUnwind(Logger, "workflow", exception);
		}
	}

	/// <summary>Stops the entity dispatcher while unwinding a failed start; a no-op when this worker runs none.</summary>
	private async Task StopQuietlyAsync(EntityDispatcher? dispatcher)
	{
		if (dispatcher is null)
		{
			return;
		}

		try
		{
			await dispatcher.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerDispatcherStopFailedDuringUnwind(Logger, "entity", exception);
		}
	}
}
