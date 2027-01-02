// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowWorker
{
	/// <summary>Registers a workflow this worker can run.</summary>
	/// <param name="workflow">The registration, binding a name and optional version to a factory.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workflow"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or a workflow with the same name and version is already registered.</exception>
	public WorkflowWorker AddWorkflow(InstanceFactory<WorkflowDefinition> workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_workflows.Add(workflow);
		}

		return this;
	}

	/// <summary>Registers several workflows at once.</summary>
	/// <param name="registrations">The registrations to add.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/>, or any element of it, is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or one of the registrations duplicates a name and version already registered.</exception>
	/// <remarks>
	/// Registration closure is checked once for the whole batch rather than per element, so a concurrent
	/// <see cref="StartAsync"/> cannot land mid-batch. Not atomic in the other direction: a duplicate part-way
	/// through leaves the registrations before it in place.
	/// </remarks>
	public WorkflowWorker AddWorkflows(params IEnumerable<InstanceFactory<WorkflowDefinition>> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			foreach (InstanceFactory<WorkflowDefinition> registration in registrations)
			{
				ArgumentNullException.ThrowIfNull(registration, nameof(registrations));
				_workflows.Add(registration);
			}
		}

		return this;
	}

	/// <summary>Refuses a step registered under an exact name of the global steps, which the engine answers itself, or under a published step name, which only a prefix answers.</summary>
	/// <param name="name">The name of the registration.</param>
	/// <param name="parameterName">The parameter the exception names.</param>
	/// <exception cref="ArgumentException">The name is reserved.</exception>
	internal static void ThrowIfReservedStepName(string name, string parameterName)
	{
		if (WorkflowGlobalSteps.IsReserved(name))
		{
			throw new ArgumentException(
				$"The step '{name}' cannot be registered: names that start with '{WorkflowGlobalSteps.PREFIX}' are reserved for the engine's global steps.",
				parameterName);
		}

		if (WorkflowPublishedSteps.IsPublished(name))
		{
			throw new ArgumentException(
				$"The step '{name}' cannot be registered: '{WorkflowPublishedSteps.PREFIX}' names, with or without a service key in front, are reserved for published steps, which are registered by their prefix.",
				parameterName);
		}
	}

	/// <summary>Refuses a prefix that is blank or that a name of a global step could match.</summary>
	/// <param name="prefix">The prefix of the registration.</param>
	/// <param name="parameterName">The parameter the exception names.</param>
	/// <exception cref="ArgumentException">The prefix is blank or reserved.</exception>
	internal static void ThrowIfReservedStepPrefix(string prefix, string parameterName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix, parameterName);
		if (WorkflowGlobalSteps.IsReserved(prefix) || WorkflowGlobalSteps.PREFIX.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException(
				$"The step prefix '{prefix}' cannot be registered: it overlaps '{WorkflowGlobalSteps.PREFIX}', which is reserved for the engine's global steps.",
				parameterName);
		}
	}

	/// <summary>Registers a step for every name that starts with the registration's name and has no registration of its own name and version.</summary>
	/// <param name="step">The registration, whose name is the prefix.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The prefix is reserved.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or the prefix is already registered.</exception>
	internal WorkflowWorker AddStepPrefix(InstanceFactory<StepDefinition> step)
	{
		ArgumentNullException.ThrowIfNull(step);
		ThrowIfReservedStepPrefix(step.Name, nameof(step));

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_steps.AddPrefix(step);
		}

		return this;
	}

	private static void ThrowIfUnaddressable(InstanceFactory<EntityDefinition> entity, string parameterName)
	{
		if (!InstanceIdRule.TryValidateEntityName(entity.Name, parameterName, out string? reason))
		{
			throw new ArgumentException(reason, parameterName);
		}
	}

	/// <summary>Registers a step this worker can run.</summary>
	/// <param name="step">The registration, binding a name and optional version to a factory.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or a step with the same name and version is already registered.</exception>
	public WorkflowWorker AddStep(InstanceFactory<StepDefinition> step)
	{
		ArgumentNullException.ThrowIfNull(step);
		ThrowIfReservedStepName(step.Name, nameof(step));

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_steps.Add(step);
		}

		return this;
	}

	/// <summary>Registers several steps at once.</summary>
	/// <param name="registrations">The registrations to add.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/>, or any element of it, is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or one of the registrations duplicates a name and version already registered.</exception>
	/// <remarks>
	/// Registration closure is checked once for the whole batch rather than per element, so a concurrent
	/// <see cref="StartAsync"/> cannot land mid-batch. Not atomic in the other direction: a duplicate part-way
	/// through leaves the registrations before it in place.
	/// </remarks>
	public WorkflowWorker AddSteps(params IEnumerable<InstanceFactory<StepDefinition>> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			foreach (InstanceFactory<StepDefinition> registration in registrations)
			{
				ArgumentNullException.ThrowIfNull(registration, nameof(registrations));
				ThrowIfReservedStepName(registration.Name, nameof(registrations));
				_steps.Add(registration);
			}
		}

		return this;
	}

	/// <summary>Registers a durable entity this worker can run.</summary>
	/// <param name="entity">The registration, binding a name to a factory.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="entity"/> breaks <see cref="InstanceIdRule"/> for an entity name, so that no entity id could hold it.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or an entity with the same name is already registered.</exception>
	/// <remarks>
	/// <strong>An entity registration has a name and no version</strong>, unlike a workflow or a step. An entity's
	/// name is half of its address (<c>@name@key</c>) and there is nowhere in that address to carry a version;
	/// the version slot is never used to hold the <em>key</em>. Registering with a non-empty version is
	/// therefore accepted by the catalog but can never be resolved, so the version is normalized away here.
	/// </remarks>
	public WorkflowWorker AddEntity(InstanceFactory<EntityDefinition> entity)
	{
		ArgumentNullException.ThrowIfNull(entity);
		ThrowIfUnaddressable(entity, nameof(entity));

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_entities.Add(Unversioned(entity));
			_entityRegistrationCount++;
		}

		return this;
	}

	/// <summary>Registers several durable entities at once.</summary>
	/// <param name="registrations">The registrations to add.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/>, or any element of it, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A name of <paramref name="registrations"/> breaks <see cref="InstanceIdRule"/> for an entity name, so that no entity id could hold it.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or one of the registrations duplicates a name already registered.</exception>
	/// <remarks>
	/// Registration closure is checked once for the whole batch rather than per element, so a concurrent
	/// <see cref="StartAsync"/> cannot land mid-batch. Not atomic in the other direction: a duplicate part-way
	/// through leaves the registrations before it in place.
	/// </remarks>
	public WorkflowWorker AddEntities(params IEnumerable<InstanceFactory<EntityDefinition>> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			foreach (InstanceFactory<EntityDefinition> registration in registrations)
			{
				ArgumentNullException.ThrowIfNull(registration, nameof(registrations));
				ThrowIfUnaddressable(registration, nameof(registrations));
				_entities.Add(Unversioned(registration));
				_entityRegistrationCount++;
			}
		}

		return this;
	}

	/// <summary>Adds a middleware component wrapping every workflow-body execution.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own replay of the workflow body.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="middleware"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started.</exception>
	/// <remarks>
	/// The first component registered is the outermost: it runs first on the way in and last on the way out. See
	/// <see cref="WorkflowDispatcher.Use"/> for what the shared context carries.
	/// </remarks>
	public WorkflowWorker UseWorkflowMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_workflowMiddleware.Add(middleware);
		}

		return this;
	}

	/// <summary>Adds a middleware component wrapping every step invocation.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own step invocation.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="middleware"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started.</exception>
	/// <remarks>
	/// The first component registered is the outermost: it runs first on the way in and last on the way out. See
	/// <see cref="StepDispatcher.Use"/> for which failures reach middleware and which are caught beneath it.
	/// </remarks>
	public WorkflowWorker UseStepMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_stepMiddleware.Add(middleware);
		}

		return this;
	}

	/// <summary>Adds a middleware component wrapping every entity batch's dispatch.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own batch fold.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="middleware"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started.</exception>
	/// <remarks>
	/// The first component registered is the outermost: it runs first on the way in and last on the way out. See
	/// <see cref="EntityDispatcher.Use"/> for what the shared context carries and what a short-circuit defaults to.
	/// Registered even when this worker ends up building no entity dispatcher at all (no entities were added);
	/// <see cref="BuildEntityDispatcher"/> simply has nothing to apply the registrations to in that case.
	/// </remarks>
	public WorkflowWorker UseEntityMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_entityMiddleware.Add(middleware);
		}

		return this;
	}
}
