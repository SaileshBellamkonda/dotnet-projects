// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Provides extension methods for configuring the Workflow worker builder with steps and workflows.
/// </summary>
/// <remarks>
/// <para>
/// This static class contains extension methods that enable automatic registration of annotated steps and workflows
/// with the Workflow worker builder. The methods scan interface types for methods decorated with <see cref="StepAttribute"/>
/// and automatically register them as steps with proper naming and versioning.
/// </para>
/// <para>
/// The extension methods support both standard and keyed dependency injection scenarios, making them suitable for multi-tenant
/// applications where different tenants may require isolated step implementations.
/// </para>
/// </remarks>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="StepAttribute"/>
public static class WorkflowWorkerRegistrationExtensions
{
	/// <summary>
	/// Registers all annotated steps from the specified interface type with the worker builder.
	/// </summary>
	/// <typeparam name="TService">The interface type containing step methods decorated with <see cref="StepAttribute"/>.</typeparam>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios. When provided, step names are prefixed with the key.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <remarks>
	/// <para>
	/// This generic overload provides type-safe registration of step interfaces. It scans all public methods on the
	/// <typeparamref name="TService"/> interface, and on the interfaces it extends, for <see cref="StepAttribute"/>
	/// decorations and registers each annotated method as a step.
	/// </para>
	/// <para>
	/// When <paramref name="serviceKey"/> is provided, step names are prefixed with the key value (e.g., "tenant1/StepName")
	/// to support multi-tenant scenarios where different tenants need isolated step implementations.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddAnnotatedStepsFromInterface<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TService>(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null)
		=> builder.AddAnnotatedStepsFromInterface(typeof(TService), serviceKey);

	/// <summary>
	/// Registers all annotated steps from the specified interface type with the worker builder.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="interfaceType">The interface type to scan for step methods decorated with <see cref="StepAttribute"/>.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios. When provided, step names are prefixed with the key.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="interfaceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="interfaceType"/> is not an interface type.</exception>
	/// <remarks>
	/// <para>
	/// This method performs runtime scanning of the provided interface type to discover step methods. Each public method
	/// decorated with <see cref="StepAttribute"/> is registered as a step using <see cref="MethodStep"/>.
	/// The methods of the interfaces that <paramref name="interfaceType"/> extends, at any depth, are registered with its own, and run on
	/// the service registered for <paramref name="interfaceType"/>. Register an interface or the one that extends it, not both: two
	/// registrations of one name and version are refused when the worker is built.
	/// </para>
	/// <para>
	/// The method supports both static and instance methods. For instance methods, the step implementation will resolve
	/// the interface from the service provider (using keyed resolution if <paramref name="serviceKey"/> is provided). For static
	/// methods, no service resolution occurs.
	/// </para>
	/// <para>
	/// When <paramref name="serviceKey"/> is provided, step names are prefixed with "{serviceKey}/{stepName}" pattern
	/// to enable tenant isolation in multi-tenant applications.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddAnnotatedStepsFromInterface(
		this IWorkflowWorkerBuilder builder,
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type interfaceType,
		string? serviceKey = null)
	{
		// Validate input arguments
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(interfaceType);

		// Ensure the provided type is an interface
		if (!interfaceType.IsInterface)
		{
			throw new ArgumentException($"Type {interfaceType} is not an interface", nameof(interfaceType));
		}

		return builder.AddSteps(interfaceType, MethodsOf(interfaceType), serviceKey);
	}

	/// <summary>Gets the methods of an interface and of every interface it extends.</summary>
	/// <param name="interfaceType">The interface to read.</param>
	/// <returns>The methods, each once.</returns>
	/// <remarks><see cref="Type.GetMethods()"/> of an interface returns only what it declares.</remarks>
	private static IEnumerable<MethodInfo> MethodsOf([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type interfaceType)
		=> interfaceType.GetInterfaces().Prepend(interfaceType).SelectMany(static type => type.GetMethods());

	/// <summary>Registers as steps those of <paramref name="methods"/> that carry <see cref="StepAttribute"/>.</summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="interfaceType">The interface whose service runs an instance method.</param>
	/// <param name="methods">The candidate methods, of <paramref name="interfaceType"/> or of an interface it extends.</param>
	/// <param name="serviceKey">The key that prefixes each step name and selects the service, if any.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	private static IWorkflowWorkerBuilder AddSteps(this IWorkflowWorkerBuilder builder, Type interfaceType, IEnumerable<MethodInfo> methods, string? serviceKey)
	{
		foreach (MethodInfo methodInfo in methods)
		{
			StepAttribute? methodStepAttribute = methodInfo.GetCustomAttribute<StepAttribute>();
			if (methodStepAttribute is not null)
			{
				// A service key selects the service and prefixes the step name.
				string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
				MethodStepRegistration registration = new(interfaceType, methodInfo, key);
				builder.AddStep(
					registration.Create,
					key is null ? methodStepAttribute.Name : $"{key}/{methodStepAttribute.Name}",
					methodStepAttribute.Version);
			}
		}

		return builder;
	}

	/// <summary>
	/// Scans <paramref name="assembly"/> for workflow types and step interfaces and registers every one found.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="assembly">The assembly to scan for annotated workflow and step types.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios, applied to every discovered step interface. When provided, step names are prefixed with the key.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="assembly"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method inspects every type <paramref name="assembly"/> defines. A concrete <see cref="WorkflowDefinition"/> subtype
	/// decorated with <see cref="WorkflowAttribute"/> is registered via <see cref="WorkflowWorkerBuilderExtensions.AddAnnotatedWorkflowsFrom"/>.
	/// An interface that declares or inherits a method decorated with <see cref="StepAttribute"/> has its steps registered as
	/// <see cref="AddAnnotatedStepsFromInterface(IWorkflowWorkerBuilder, Type, string?)"/> registers them, except that a step
	/// declared by another interface of <paramref name="assembly"/> is left to that interface, so each is registered once and
	/// runs on the service of the interface that declares it. Open generic interfaces are skipped, since no service can be
	/// resolved for one; an interface that closes one registers its steps. Two interfaces that inherit one step from outside
	/// <paramref name="assembly"/> register it twice, which is refused when the worker is built. Types matching neither
	/// shape are ignored.
	/// </para>
	/// <para>
	/// Reflects over every type in the assembly, so it is not trim/AOT-safe — consistent with this project's
	/// <c>IsAotCompatible=false</c> setting, which the dynamic-proxy step clients already require.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddAnnotatedFrom(this IWorkflowWorkerBuilder builder, Assembly assembly, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(assembly);

		Type[] types = assembly.GetTypes();
		HashSet<Type> interfaces = [.. types.Where(static type => type.IsInterface && !type.IsGenericTypeDefinition)];

		foreach (Type type in types)
		{
			if (interfaces.Contains(type))
			{
				// A step that an interface of this scan declares is registered through that interface alone.
				builder.AddSteps(type, MethodsOf(type).Where(method => method.DeclaringType == type || !interfaces.Contains(method.DeclaringType!)), serviceKey);
			}
			else if (!type.IsAbstract
				&& typeof(WorkflowDefinition).IsAssignableFrom(type)
				&& type.GetCustomAttribute<WorkflowAttribute>() is not null)
			{
				builder.AddAnnotatedWorkflowsFrom(type);
			}
		}

		return builder;
	}

	/// <summary>
	/// Registers workflow management steps with the worker builder, supporting both keyed and non-keyed dependency injection.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios. When provided, enables tenant-isolated workflow management.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method registers the <see cref="IWorkflowMaintenanceSteps"/> interface and its implementation with the service collection,
	/// then registers all annotated step methods from the interface with the Workflow worker builder. The implementation provides
	/// steps for workflow lifecycle management including starting, querying, and purging workflow instances.
	/// </para>
	/// <para>
	/// The steps read and purge through a <see cref="WorkflowClient"/>, never the store contract directly — a
	/// domain step holding the storage SPI is exactly the coupling the provider collapse removes. That client is
	/// registered here rather than assumed, since <see cref="WorkflowServiceCollectionExtensions.AddWorkflowClient"/>
	/// is a separate opt-in call and a host that skipped it would otherwise fail to resolve one at the first
	/// dispatch of the purge step, long after configuration. Both registrations use <c>TryAdd</c>, so a host that
	/// calls both still gets a single client over a single store. Whichever registration runs first, the client
	/// is built with the container's <see cref="IPayloadSerializer"/> (else <see cref="JsonPayloadSerializer.Default"/>),
	/// the same one <see cref="WorkflowServiceCollectionExtensions.AddWorkflowClient"/> gives it, so registration order
	/// never changes how the purge and query steps serialize. The client likewise takes a registered
	/// <see cref="TimeProvider"/>, else <see cref="TimeProvider.System"/>.
	/// </para>
	/// <para>
	/// When <paramref name="serviceKey"/> is provided, both the client and the steps are registered keyed, over the
	/// keyed <see cref="IWorkflowStore"/>, enabling tenant-specific workflow management in multi-tenant
	/// scenarios.
	/// </para>
	/// <para>
	/// The method automatically integrates with OpenTelemetry metrics if <see cref="IMeterFactory"/> is available in the
	/// service collection, enabling observability for workflow operations.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddWorkflowMaintenanceSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			// The client these steps read and purge through. Registered here rather than assumed, because
			// AddWorkflowClient is a separate opt-in call — a host that registers these steps without it would
			// otherwise fail to resolve one at the first dispatch of the purge step, long after configuration.
			builder.Services.TryAddKeyedSingleton(serviceKey, (a, key) => new WorkflowClient(a.GetRequiredKeyedService<IWorkflowStore>(key), a.GetService<IPayloadSerializer>())
			{
				TimeProvider = a.GetService<TimeProvider>() ?? TimeProvider.System,
			});

			// Register keyed transient for workflow steps
			builder.Services.TryAddKeyedTransient<IWorkflowMaintenanceSteps>(serviceKey, (a, key) =>
				new WorkflowMaintenanceSteps(a.GetRequiredKeyedService<WorkflowClient>(key), a.GetService<IMeterFactory>()));
		}
		else
		{
			builder.Services.TryAddSingleton(a => new WorkflowClient(a.GetRequiredService<IWorkflowStore>(), a.GetService<IPayloadSerializer>())
			{
				TimeProvider = a.GetService<TimeProvider>() ?? TimeProvider.System,
			});

			// Register transient for workflow steps (non-keyed DI)
			builder.Services.TryAddTransient<IWorkflowMaintenanceSteps>(a =>
				new WorkflowMaintenanceSteps(a.GetRequiredService<WorkflowClient>(), a.GetService<IMeterFactory>()));
		}
		// Register all annotated steps from the steps interface
		return builder.AddAnnotatedStepsFromInterface<IWorkflowMaintenanceSteps>(serviceKey);
	}

	/// <summary>
	/// Registers the cleanup workflow implementation with the worker builder.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <remarks>
	/// <para>
	/// This method registers the <see cref="CleanupWorkflowV2"/> workflow type with the Workflow worker builder,
	/// enabling the worker to execute cleanup workflows that manage removal of old workflow instances.
	/// </para>
	/// <para>
	/// The cleanup workflow is automatically discovered through its <see cref="WorkflowAttribute"/> decoration
	/// and registered with the name and version specified in <see cref="WorkflowConstants"/>.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddCleanupWorkflow(this IWorkflowWorkerBuilder builder)
		=> builder.AddAnnotatedWorkflowsFrom(typeof(CleanupWorkflowV2));

	/// <summary>
	/// Registers the built-in workflow that makes entity calls, so that a caller outside any workflow can call an entity
	/// and read its reply.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Its name is <see cref="WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME"/> and its input an
	/// <see cref="EntityCallWorkflowInput"/>. The REST API's entity call route starts it, and answers <c>501</c> unless a
	/// healthy worker of the task hub publishes it in the worker registry, so the worker needs
	/// <see cref="WorkflowWorkerOptions.PublishRegistry"/> left on and a store that keeps the registry.
	/// </para>
	/// <para>
	/// The call itself runs on whichever worker takes the instance and the entity, like any workflow and entity.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddEntityCallWorkflow(this IWorkflowWorkerBuilder builder)
		=> builder.AddAnnotatedWorkflowsFrom(typeof(EntityCallWorkflow));

	/// <summary>
	/// Registers the built-in workflow that sends one event to a workflow instance, for host code that can start an
	/// instance and cannot raise the event itself.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Its name is <see cref="WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME"/> and its input an
	/// <see cref="EventRelayWorkflowInput"/>. The input names the target, so start it hidden, and only from trusted host
	/// code that chose the target. <see cref="EventRelay.IsServedAsync"/> tells whether a worker can run it.
	/// </para>
	/// <para>
	/// Upgrade the API hosts of the task hub before a worker registers it: an API host that does not know the name lets
	/// a caller who may start any workflow choose the target.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddEventRelayWorkflow(this IWorkflowWorkerBuilder builder)
		=> builder.AddAnnotatedWorkflowsFrom(typeof(EventRelayWorkflow));
}
