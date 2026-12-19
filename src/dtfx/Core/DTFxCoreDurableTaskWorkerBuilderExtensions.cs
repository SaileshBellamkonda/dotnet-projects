// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Core.Internal;

using Microsoft.Extensions.Hosting;

namespace GoldBull.DTFx.Core;

/// <summary>
/// Provides extension methods for configuring the Durable Task Framework worker builder with activities and orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// This static class contains extension methods that enable automatic registration of annotated activities and orchestrations
/// with the DTFx worker builder. The methods scan interface types for methods decorated with <see cref="ActivityAttribute"/>
/// and automatically register them as DTFx activities with proper naming and versioning.
/// </para>
/// <para>
/// The extension methods support both standard and keyed dependency injection scenarios, making them suitable for multi-tenant
/// applications where different tenants may require isolated activity implementations.
/// </para>
/// </remarks>
/// <seealso cref="IDurableTaskWorkerBuilder"/>
/// <seealso cref="ActivityAttribute"/>
public static class DTFxCoreDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers all annotated activities from the specified interface type with the worker builder.
	/// </summary>
	/// <typeparam name="TService">The interface type containing activity methods decorated with <see cref="ActivityAttribute"/>.</typeparam>
	/// <param name="builder">The durable task worker builder to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios. When provided, activity names are prefixed with the key.</param>
	/// <param name="cancelOnHostStopping">
	/// <see langword="true"/> to hand every <see cref="CancellationToken"/> parameter of these activities the
	/// <see cref="IHostApplicationLifetime.ApplicationStopping"/> token of the host; <see langword="false"/> (the default), or a container
	/// without an <see cref="IHostApplicationLifetime"/>, hands them <see cref="CancellationToken.None"/>. An activity that stops on the
	/// token ends with <see cref="OperationCanceledException"/>, which the framework treats as a failure of the activity, not as work for
	/// another worker to take again. Use it for activities that may fail and be retried by a retry policy of the orchestration, never for a
	/// change that must happen once.
	/// </param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <remarks>
	/// <para>
	/// This generic overload provides type-safe registration of activity interfaces. It scans all public methods of the
	/// <typeparamref name="TService"/> interface and of the interfaces it extends for <see cref="ActivityAttribute"/> decorations
	/// and registers each annotated method as a DTFx activity.
	/// </para>
	/// <para>
	/// When <paramref name="serviceKey"/> is provided, activity names are prefixed with the key value (e.g., "tenant1/ActivityName")
	/// to support multi-tenant scenarios where different tenants need isolated activity implementations.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddAnnotatedActivitiesFromInterface<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TService>(
		this IDurableTaskWorkerBuilder builder,
		string? serviceKey = null,
		bool cancelOnHostStopping = false)
		=> builder.AddAnnotatedActivitiesFromInterface(typeof(TService), serviceKey, cancelOnHostStopping);

	/// <summary>
	/// Registers all annotated activities from the specified interface type with the worker builder.
	/// </summary>
	/// <param name="builder">The durable task worker builder to configure.</param>
	/// <param name="interfaceType">The interface type to scan for activity methods decorated with <see cref="ActivityAttribute"/>.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios. When provided, activity names are prefixed with the key.</param>
	/// <param name="cancelOnHostStopping">
	/// <see langword="true"/> to hand every <see cref="CancellationToken"/> parameter of these activities the
	/// <see cref="IHostApplicationLifetime.ApplicationStopping"/> token of the host; <see langword="false"/> (the default), or a container
	/// without an <see cref="IHostApplicationLifetime"/>, hands them <see cref="CancellationToken.None"/>. An activity that stops on the
	/// token ends with <see cref="OperationCanceledException"/>, which the framework treats as a failure of the activity, not as work for
	/// another worker to take again. Use it for activities that may fail and be retried by a retry policy of the orchestration, never for a
	/// change that must happen once.
	/// </param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="interfaceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="interfaceType"/> is not an interface type.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the installed <c>LLL.DurableTask.Worker</c> version is not compatible with <see cref="InternalMethodTaskActivity"/> (checked once per process).</exception>
	/// <exception cref="NotSupportedException">Thrown when an annotated method returns an awaitable other than <see cref="Task"/> or <see cref="Task{TResult}"/>, for example <see cref="ValueTask"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method performs runtime scanning of the provided interface type to discover activity methods. Each public method
	/// decorated with <see cref="ActivityAttribute"/> is registered as a DTFx activity using <see cref="InternalMethodTaskActivity"/>.
	/// The methods of the interfaces that <paramref name="interfaceType"/> extends, at any depth, are registered with its own, and run on
	/// the service registered for <paramref name="interfaceType"/>. Register an interface or the one that extends it, not both: two
	/// registrations of one name and version are refused when the worker is built.
	/// </para>
	/// <para>
	/// The method supports both static and instance methods. For instance methods, the activity implementation will resolve
	/// the interface from the service provider (using keyed resolution if <paramref name="serviceKey"/> is provided). For static
	/// methods, no service resolution occurs.
	/// </para>
	/// <para>
	/// When <paramref name="serviceKey"/> is provided, activity names are prefixed with "{serviceKey}/{activityName}" pattern
	/// to enable tenant isolation in multi-tenant applications.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddAnnotatedActivitiesFromInterface(
		this IDurableTaskWorkerBuilder builder,
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] Type interfaceType,
		string? serviceKey = null,
		bool cancelOnHostStopping = false)
	{
		// Validate input arguments
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(interfaceType);

		// Ensure the provided type is an interface
		if (!interfaceType.IsInterface)
		{
			throw new ArgumentException($"Type {interfaceType} is not an interface", nameof(interfaceType));
		}

		// Fail worker start-up, not the first activity run, when the upstream binder that the runner depends on has changed
		InternalMethodTaskActivity.EnsureCompatible();

		// With a service key the activity names are prefixed and the keyed service runs the activity; a blank key counts as none
		bool isKeyed = !string.IsNullOrWhiteSpace(serviceKey);
		Func<IServiceProvider, object> resolveService = isKeyed
			? provider => provider.GetRequiredKeyedService(interfaceType, serviceKey)
			: provider => provider.GetRequiredService(interfaceType);

		// Register each public method with [Activity] attribute as a durable task activity. GetMethods() of an interface returns
		// only what it declares, so the interfaces it extends are read too
		foreach (MethodInfo methodInfo in interfaceType.GetInterfaces().Prepend(interfaceType).SelectMany(static type => type.GetMethods()))
		{
			ActivityAttribute? methodActivityAttribute = methodInfo.GetCustomAttribute<ActivityAttribute>();
			if (methodActivityAttribute is null)
			{
				continue;
			}

			// Reject an awaitable that the runner would not await, at worker start-up and not at the first run
			InternalMethodTaskActivity.EnsureSupportedReturnType(methodInfo);

			string activityName = isKeyed ? $"{serviceKey}/{methodActivityAttribute.Name}" : methodActivityAttribute.Name!;

			// InternalMethodTaskActivity, not the upstream MethodTaskActivity: it works around the serialization and invocation
			// limits of the upstream class (generic activity methods, date-shaped argument text); see its remarks
			builder.AddActivity(
				provider => new InternalMethodTaskActivity(
					methodInfo.IsStatic ? null : resolveService(provider),
					methodInfo,
					cancelOnHostStopping ? provider.GetService<IHostApplicationLifetime>()?.ApplicationStopping ?? CancellationToken.None : CancellationToken.None),
				activityName,
				methodActivityAttribute.Version);
		}

		return builder;
	}

	/// <summary>
	/// Registers orchestration management activities with the worker builder, supporting both keyed and non-keyed dependency injection.
	/// </summary>
	/// <param name="builder">The durable task worker builder to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios. When provided, enables tenant-isolated orchestration management.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method registers the <see cref="IOrchestrationActivities"/> interface and its implementation with the service collection,
	/// then registers all annotated activity methods from the interface with the DTFx worker builder. The implementation provides
	/// activities for orchestration lifecycle management including starting, querying, and purging orchestration instances.
	/// </para>
	/// <para>
	/// When <paramref name="serviceKey"/> is provided, the method registers a keyed transient service that resolves keyed
	/// <see cref="IOrchestrationServiceClient"/> and <see cref="IOrchestrationServicePurgeClient"/> instances, enabling
	/// tenant-specific orchestration management in multi-tenant scenarios.
	/// </para>
	/// <para>
	/// The method automatically integrates with OpenTelemetry metrics if <see cref="IMeterFactory"/> is available in the
	/// service collection, enabling observability for orchestration operations.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddOrchestrationActivities(this IDurableTaskWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			// Register keyed transient for orchestration activities
			builder.Services.TryAddKeyedTransient<IOrchestrationActivities>(serviceKey, (a, _) =>
			{
				IOrchestrationServiceClient orchestrationClient = a.GetRequiredKeyedService<IOrchestrationServiceClient>(serviceKey);
				IOrchestrationServicePurgeClient orchestrationPurgeClient = a.GetRequiredKeyedService<IOrchestrationServicePurgeClient>(serviceKey);
				IMeterFactory? meterFactory = a.GetService<IMeterFactory>();
				return new OrchestrationActivities(orchestrationClient, orchestrationPurgeClient, meterFactory);
			});
		}
		else
		{
			// Register transient for orchestration activities (non-keyed DI)
			builder.Services.TryAddTransient<IOrchestrationActivities>((a) =>
			{
				IOrchestrationServiceClient orchestrationClient = a.GetRequiredService<IOrchestrationServiceClient>();
				IOrchestrationServicePurgeClient orchestrationPurgeClient = a.GetRequiredService<IOrchestrationServicePurgeClient>();
				IMeterFactory? meterFactory = a.GetService<IMeterFactory>();
				return new OrchestrationActivities(orchestrationClient, orchestrationPurgeClient, meterFactory);
			});
		}
		// Register all annotated activities from the orchestration activities interface
		return builder.AddAnnotatedActivitiesFromInterface<IOrchestrationActivities>(serviceKey);
	}

	/// <summary>
	/// Registers the cleanup orchestration implementation with the worker builder.
	/// </summary>
	/// <param name="builder">The durable task worker builder to configure.</param>
	/// <returns>The <paramref name="builder"/> instance for method chaining.</returns>
	/// <remarks>
	/// <para>
	/// This method registers the <see cref="CleanupOrchestrationV2"/> orchestration type with the DTFx worker builder,
	/// enabling the worker to execute cleanup orchestrations that manage removal of old orchestration instances.
	/// </para>
	/// <para>
	/// The cleanup orchestration is automatically discovered through its <see cref="OrchestrationAttribute"/> decoration
	/// and registered with the name and version specified in <see cref="DTFxCoreConstants"/>.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddCleanupOrchestration(this IDurableTaskWorkerBuilder builder)
		=> builder.AddAnnotatedOrchestrationsFrom(typeof(CleanupOrchestrationV2));
}
