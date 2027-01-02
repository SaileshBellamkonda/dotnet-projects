// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Registers the first-party workflow hosting layer: a worker that dispatches workflows and steps, and a client
/// for starting and querying them.
/// </summary>
/// <remarks>
/// Neither method registers a storage provider — an <see cref="IWorkflowStore"/> must already be registered,
/// keyed identically when <c>serviceKey</c> is used. This is the same two-registration pattern every storage
/// provider in this repo follows: the provider registers the storage implementation, this class registers the
/// hosting layer that consumes it.
/// </remarks>
public static class WorkflowServiceCollectionExtensions
{
	/// <summary>The longest period a <see cref="PeriodicTimer"/> accepts.</summary>
	private static readonly TimeSpan _maxTimerPeriod = TimeSpan.FromMilliseconds(0xFFFFFFFE);

	/// <summary>
	/// Registers a workflow worker: a hosted service that dispatches workflows and steps against whatever
	/// <see cref="IWorkflowStore"/> is registered.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="configure">Registers workflows, steps, and dispatch middleware on the worker builder.</param>
	/// <param name="serviceKey">
	/// When set, both the registered <see cref="WorkflowWorker"/> and the <see cref="IWorkflowStore"/> it
	/// dispatches against are resolved as keyed services under this key, for a multi-hub host running one worker
	/// per hub — the worker-side counterpart to <see cref="AddWorkflowClient"/>'s own <paramref name="serviceKey"/>
	/// parameter. When <see langword="null"/>, both are resolved as ordinary, non-keyed services. Placed after
	/// <paramref name="configure"/>, not before, so an existing single-argument call
	/// (<c>AddWorkflowWorker(builder => ...)</c>) keeps compiling unchanged.
	/// </param>
	/// <param name="configureOptions">
	/// Configures this worker's tuning (<see cref="WorkflowWorkerOptions"/>) — concurrency, dispatcher counts,
	/// timeouts and retry backoff. Registered as named options under <paramref name="serviceKey"/> (or
	/// <see cref="Options.DefaultName"/> when unkeyed), so a host may configure the same options instead or in
	/// addition via the ordinary <c>services.Configure&lt;WorkflowWorkerOptions&gt;(name, ...)</c> pipeline —
	/// e.g. to bind them from a configuration section.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A keyed registration cannot use the framework's generic <c>AddHostedService&lt;T&gt;()</c> helper — it has
	/// no keyed overload — so the keyed branch registers <see cref="WorkflowWorkerHostedService"/> directly via a
	/// factory that resolves this key's own store and worker instead.
	/// <para>
	/// <strong>Payload serializer.</strong> Registers <see cref="JsonPayloadSerializer"/> as the
	/// <see cref="IPayloadSerializer"/> singleton unless one is already registered, so a host's own
	/// <c>services.AddSingleton&lt;IPayloadSerializer, MySerializer&gt;()</c> wins whether it comes before or after
	/// this call. The worker resolves it once, from the root provider, and applies it to every user payload (workflow,
	/// step and entity inputs and outputs, event data, status, entity state and replies); a keyed worker uses the
	/// same non-keyed instance. The engine's history events and message envelopes are a fixed JSON wire format
	/// that no registered serializer touches.
	/// </para>
	/// <para>
	/// <c>ValidateOnStart</c> means a misconfigured worker (a zero concurrency limit, an inverted renewal band,
	/// ...) fails host startup outright rather than surfacing as a confusing runtime symptom the first time the
	/// worker actually dispatches.
	/// </para>
	/// <para>
	/// <strong>Logs.</strong> Registers <see cref="WorkflowLogCaptureProvider"/> among the logging providers, through which
	/// the worker keeps what workflows and steps log unless <see cref="WorkflowWorkerOptions.CaptureLogs"/> is set to
	/// <see langword="false"/>. Clearing the providers (<c>ClearProviders</c>) after this call removes it.
	/// </para>
	/// <para>
	/// <strong>Clock.</strong> A <see cref="TimeProvider"/> registered in the container, non-keyed, is the clock of the
	/// worker: it drives polling, lease renewal, step attempt timeouts and heartbeats, and stamps the turns that workflow
	/// code reads its time from. Without one, <see cref="TimeProvider.System"/> is used. A clock that nobody advances
	/// stops the worker.
	/// </para>
	/// <para>
	/// <strong>Idempotent per key.</strong> Two calls for the same <paramref name="serviceKey"/> (including two
	/// unkeyed calls) accumulate onto the <em>same</em> <see cref="WorkflowWorkerBuilder"/> — found by scanning
	/// <paramref name="services"/> for the marker instance the first call registered — rather than each building
	/// its own, disconnected builder. Without this, the second call's registrations would be silently discarded
	/// (the shared <see cref="WorkflowWorker"/> singleton is registered with <c>TryAdd*</c>, so only the first
	/// call's builder ever wins) while its hosted-service registration would NOT be deduplicated the same way
	/// (<c>AddHostedService</c>/<c>AddSingleton&lt;IHostedService&gt;</c> always add), so a second call produced a
	/// second hosted service that tried to start the same already-started worker and threw. A caller wiring
	/// annotated steps from several assemblies via repeated <c>AddWorkflowWorker(builder => ...)</c> calls for the
	/// same key is exactly the scenario this fixes.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddWorkflowWorker(
		this IServiceCollection services,
		Action<IWorkflowWorkerBuilder>? configure = null,
		string? serviceKey = null,
		Action<WorkflowWorkerOptions>? configureOptions = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton<IPayloadSerializer>(JsonPayloadSerializer.Default);

		// Inert outside a worker's capture, so it is registered before the options say whether a worker captures.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, WorkflowLogCaptureProvider>());

		object? markerKey = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		ServiceDescriptor? existingMarker = services.FirstOrDefault(descriptor =>
			descriptor.ServiceType == typeof(WorkflowWorkerBuilder)
			&& descriptor.IsKeyedService == (markerKey is not null)
			&& (markerKey is null || Equals(descriptor.ServiceKey, markerKey)));

		bool isFirstRegistration = existingMarker is null;
		WorkflowWorkerBuilder builder;
		if (existingMarker is null)
		{
			builder = new WorkflowWorkerBuilder(services);
			if (markerKey is null)
			{
				services.AddSingleton(builder);
			}
			else
			{
				services.AddKeyedSingleton(markerKey, builder);
			}
		}
		else
		{
			builder = (WorkflowWorkerBuilder)(markerKey is null
				? existingMarker.ImplementationInstance!
				: existingMarker.KeyedImplementationInstance!);
		}

		configure?.Invoke(builder);

		// A blank key registers the unkeyed worker, which reads the default options
		string optionsName = markerKey as string ?? Options.DefaultName;
		OptionsBuilder<WorkflowWorkerOptions> optionsBuilder = services.AddOptions<WorkflowWorkerOptions>(optionsName);
		if (configureOptions is not null)
		{
			optionsBuilder.Configure(configureOptions);
		}

		// Validators run once per configured VALUE, not once per call that contributed to it, so this chain is
		// built only on the first call for this key — a second call adding another identical set would just
		// re-check the same final options object redundantly.
		if (isFirstRegistration)
		{
			optionsBuilder
				.Validate(o => o.MaxConcurrentWorkflows > 0, "MaxConcurrentWorkflows must be greater than zero.")
				.Validate(o => o.MaxConcurrentSteps > 0, "MaxConcurrentSteps must be greater than zero.")
				.Validate(o => o.MaxConcurrentEntities > 0, "MaxConcurrentEntities must be greater than zero.")
				.Validate(o => o.WorkflowDispatcherCount > 0, "WorkflowDispatcherCount must be greater than zero.")
				.Validate(o => o.StepDispatcherCount > 0, "StepDispatcherCount must be greater than zero.")
				.Validate(o => o.EntityDispatcherCount > 0, "EntityDispatcherCount must be greater than zero.")
				.Validate(o => o.GracefulStopTimeout >= TimeSpan.Zero, "GracefulStopTimeout must not be negative.")
				.Validate(o => o.MinRenewalInterval > TimeSpan.Zero, "MinRenewalInterval must be greater than zero.")
				.Validate(o => o.MaxRenewalInterval >= o.MinRenewalInterval, "MaxRenewalInterval must be greater than or equal to MinRenewalInterval.")
				.Validate(o => o.RenewalSafetyMargin >= TimeSpan.Zero, "RenewalSafetyMargin must not be negative.")
				.Validate(o => o.MaxDeliveryAttempts >= 0, "MaxDeliveryAttempts must not be negative.")
				.Validate(o => o.MaxBackoff >= TimeSpan.Zero, "MaxBackoff must not be negative.")
				.Validate(o => o.RetryDelayBase > TimeSpan.Zero, "RetryDelayBase must be greater than zero.")
				.Validate(o => o.RetryDelayMax >= o.RetryDelayBase, "RetryDelayMax must be greater than or equal to RetryDelayBase.")
				.Validate(o => o.InstanceCountRefreshInterval > TimeSpan.Zero, "InstanceCountRefreshInterval must be greater than zero.")
				.Validate(o => o.MaxLogEntryBytes > 0, "MaxLogEntryBytes must be greater than zero.")
				.Validate(o => o.MaxLogEntriesPerExecution > 0, "MaxLogEntriesPerExecution must be greater than zero.")
				.Validate(o => o.HeartbeatInterval > TimeSpan.Zero && o.HeartbeatInterval <= WorkflowWorkerRegistryLimits.MaxHeartbeatInterval, "HeartbeatInterval must be greater than zero and at most one day.")
				.Validate(o => o.WorkerId is null || WorkflowWorkerRegistryLimits.IsValidWorkerId(o.WorkerId), "WorkerId must be a non-blank id of at most 255 characters without control characters, or null.")
				.ValidateOnStart();

			if (string.IsNullOrWhiteSpace(serviceKey))
			{
				services.AddHostedService<WorkflowWorkerHostedService>();
				services.TryAddSingleton(provider => builder.Build(provider));
			}
			else
			{
				services.TryAddKeyedSingleton(serviceKey, (provider, _) => builder.Build(provider, serviceKey));
				services.AddSingleton<IHostedService>(provider => new WorkflowWorkerHostedService(
					provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey),
					provider.GetRequiredKeyedService<WorkflowWorker>(serviceKey)));
			}
		}

		return services;
	}

	/// <summary>
	/// Registers a <see cref="WorkflowClient"/> for starting, inspecting and signalling workflows against whatever
	/// <see cref="IWorkflowStore"/> is registered.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="serviceKey">
	/// When set, both the registered <see cref="WorkflowClient"/> and the <see cref="IWorkflowStore"/> it consumes
	/// are resolved as keyed services under this key, for multi-tenant scenarios. When <see langword="null"/>,
	/// both are resolved as ordinary, non-keyed services.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Registers <see cref="JsonPayloadSerializer"/> as the <see cref="IPayloadSerializer"/> singleton unless one
	/// is already registered (so a host's own registration wins whether it comes before or after this call), and
	/// gives the client the non-keyed <see cref="IPayloadSerializer"/> for the user payloads it sends — workflow
	/// inputs and raised-event inputs — the same instance <see cref="WorkflowWorkerBuilder"/> gives the worker side.
	/// A host that swaps in its own serializer must register it non-keyed for both sides to agree, even when the
	/// client itself is keyed (a keyed client deliberately shares the non-keyed serializer) — otherwise the client
	/// would write payloads in a shape the worker's own serializer can no longer read back. The client's message
	/// envelopes and history events never use it: they are a fixed JSON wire format.
	/// <para>
	/// A <see cref="TimeProvider"/> registered in the container, non-keyed, is the clock of the client: it stamps the
	/// instances the client starts, computes schedule due times and measures the timeout of
	/// <see cref="WorkflowClient.WaitForCompletionAsync"/>. Without one, <see cref="TimeProvider.System"/> is used.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddWorkflowClient(this IServiceCollection services, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton<IPayloadSerializer>(JsonPayloadSerializer.Default);

		// A null key is the unkeyed registration.
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		services.TryAddKeyedSingleton(key, (provider, _) => new WorkflowClient(
			provider.GetRequiredKeyedService<IWorkflowStore>(key),
			provider.GetService<IPayloadSerializer>())
		{
			TimeProvider = provider.GetService<TimeProvider>() ?? TimeProvider.System,
		});
		// Both the concrete type and the interfaces resolve to the SAME instance. Registering an interface
		// separately would mint a second client, and a caller holding one would not see state the other cached.
		services.TryAddKeyedSingleton<IWorkflowClient>(key, (provider, _) => provider.GetRequiredKeyedService<WorkflowClient>(key));
		services.TryAddKeyedSingleton<IWorkflowApprovalClient>(key, (provider, _) => provider.GetRequiredKeyedService<WorkflowClient>(key));
		services.TryAddKeyedSingleton<IWorkflowScheduleClient>(key, (provider, _) => provider.GetRequiredKeyedService<WorkflowClient>(key));

		return services;
	}

	/// <summary>
	/// Registers an opt-in hosted service that delivers a store's approval notices to a gate.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="gate">Creates the gate notices are delivered to, once, from the root provider.</param>
	/// <param name="configure">Configures the <see cref="WorkflowApprovalGateOptions"/> delivery runs with.</param>
	/// <param name="serviceKey">
	/// When set, the <see cref="IWorkflowStore"/> whose notices are delivered is resolved as a keyed service under this
	/// key, for a multi-hub host delivering each hub's notices separately — the same convention
	/// <see cref="AddWorkflowWorker"/> and <see cref="AddWorkflowClient"/> use. When <see langword="null"/>, it is
	/// resolved as an ordinary, non-keyed service.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="gate"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="configure"/> leaves a concurrency or retry delay that is not positive, a longest delay shorter than the first, or a negative stop timeout.</exception>
	/// <remarks>
	/// Never registered implicitly: a gate is optional, since approvals can be read and decided through
	/// <see cref="IWorkflowApprovalClient"/> alone. It needs no worker in the same process, and several processes may
	/// run it against one store. The host fails to start when the store does not implement
	/// <see cref="IWorkflowApprovalStore"/>.
	/// </remarks>
	public static IServiceCollection AddWorkflowApprovalGate(
		this IServiceCollection services,
		Func<IServiceProvider, IWorkflowApprovalGate> gate,
		Action<WorkflowApprovalGateOptions>? configure = null,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(gate);

		WorkflowApprovalGateOptions options = new();
		configure?.Invoke(options);

		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxConcurrentNotices, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.RetryDelayBase, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.RetryDelayMax, options.RetryDelayBase, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.GracefulStopTimeout, TimeSpan.Zero, nameof(configure));

		services.AddSingleton<IHostedService>(provider => new WorkflowApprovalGateHostedService(
			string.IsNullOrWhiteSpace(serviceKey)
				? provider.GetRequiredService<IWorkflowStore>()
				: provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey),
			approvals => new WorkflowApprovalGateDispatcher(approvals, gate(provider))
			{
				MaxConcurrentNotices = options.MaxConcurrentNotices,
				RetryDelayBase = options.RetryDelayBase,
				RetryDelayMax = options.RetryDelayMax,
				GracefulStopTimeout = options.GracefulStopTimeout,
				TimeProvider = provider.GetService<TimeProvider>() ?? TimeProvider.System,
				Logger = provider.GetService<ILoggerFactory>()?.CreateLogger<WorkflowApprovalGateDispatcher>()
					?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
				Meter = provider.GetService<IMeterFactory>()?.Create(WorkflowEngineMeter.Instance.Name, "V1") ?? WorkflowEngineMeter.Instance,
			}));

		return services;
	}

	/// <summary>
	/// Registers an opt-in hosted service that periodically runs a registered store's own maintenance and, when
	/// configured, purges old terminal instances.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="configure">Configures the <see cref="WorkflowStoreMaintenanceOptions"/> this service runs with.</param>
	/// <param name="serviceKey">
	/// When set, the <see cref="IWorkflowStore"/> this service maintains and purges is resolved as a keyed service
	/// under this key, for a multi-hub host running one maintenance loop per hub — the same convention
	/// <see cref="AddWorkflowWorker"/> and <see cref="AddWorkflowClient"/> use. When <see langword="null"/>, it is
	/// resolved as an ordinary, non-keyed service.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="WorkflowStoreMaintenanceOptions.Interval"/> is not positive or is longer than a timer supports,
	/// or <see cref="WorkflowStoreMaintenanceOptions.PurgeBatchSize"/> or
	/// <see cref="WorkflowStoreMaintenanceOptions.MaxPurgeBatchesPerRound"/> is not positive.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <see cref="WorkflowStoreMaintenanceOptions.PurgeStatuses"/> is empty (which would mean "no status filter" to the store)
	/// or names a status that is not terminal, so a purge could delete a running instance.
	/// </exception>
	/// <remarks>
	/// Never registered implicitly by <see cref="AddWorkflowWorker"/> or <see cref="AddWorkflowClient"/> — a store
	/// commonly backs several processes (a worker host and an API host, say), and only one of them should actually
	/// run maintenance against it. A host may call this once per store, on whichever process it designates: a second
	/// call for the same <paramref name="serviceKey"/> registers nothing, so one store never gets two maintenance loops.
	/// </remarks>
	public static IServiceCollection AddWorkflowStoreMaintenance(
		this IServiceCollection services,
		Action<WorkflowStoreMaintenanceOptions>? configure = null,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		WorkflowStoreMaintenanceOptions options = new();
		configure?.Invoke(options);

		// Checked here, at registration, because a bad value would otherwise fail inside the background loop or, worse, purge
		// instances that are still running
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Interval, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Interval, _maxTimerPeriod, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.PurgeBatchSize, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPurgeBatchesPerRound, nameof(configure));

		if (options.PurgeStatuses is not { Count: > 0 })
		{
			throw new ArgumentException("PurgeStatuses must name at least one terminal status: an empty list means \"no status filter\" to the store.", nameof(configure));
		}

		foreach (WorkflowStatus status in options.PurgeStatuses)
		{
			if (!status.IsTerminal())
			{
				throw new ArgumentException($"PurgeStatuses may hold terminal statuses only, but names '{status}': the purge would delete instances that are not finished.", nameof(configure));
			}
		}

		MaintenanceRegistration registration = new(string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey);
		if (services.Any(descriptor => descriptor.ServiceType == typeof(MaintenanceRegistration) && registration.Equals(descriptor.ImplementationInstance)))
		{
			return services;
		}

		services.AddSingleton(registration);

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			services.AddHostedService(provider => new WorkflowStoreMaintenanceHostedService(
				provider.GetRequiredService<IWorkflowStore>(),
				options,
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				provider.GetService<ILoggerFactory>()?.CreateLogger<WorkflowStoreMaintenanceHostedService>()
					?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));
		}
		else
		{
			services.AddSingleton<IHostedService>(provider => new WorkflowStoreMaintenanceHostedService(
				provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey),
				options,
				provider.GetService<TimeProvider>() ?? TimeProvider.System,
				provider.GetService<ILoggerFactory>()?.CreateLogger<WorkflowStoreMaintenanceHostedService>()
					?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));
		}

		return services;
	}

	/// <summary>
	/// Registers an opt-in hosted service that starts the workflows of a store's schedules when they are due.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="configure">Configures the <see cref="WorkflowSchedulerOptions"/> the scheduler runs with.</param>
	/// <param name="serviceKey">
	/// When set, the <see cref="IWorkflowStore"/> whose schedules are run is resolved as a keyed service under this key,
	/// for a host that runs one scheduler per hub. When <see langword="null"/>, it is resolved as an ordinary, non-keyed
	/// service.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="WorkflowSchedulerOptions.PollInterval"/> is not positive or is longer than a timer supports,
	/// <see cref="WorkflowSchedulerOptions.LeaseDuration"/> is not positive, or
	/// <see cref="WorkflowSchedulerOptions.MaxStartsPerRound"/> is less than 1.
	/// </exception>
	/// <remarks>
	/// Never registered implicitly. It runs in a worker host or an API host, and needs no worker in the same process; a
	/// second call for the same <paramref name="serviceKey"/> registers nothing. Several processes may run it against one
	/// store: a due time starts one instance. The host fails to start when the store does not implement
	/// <see cref="IWorkflowScheduleStore"/>.
	/// </remarks>
	public static IServiceCollection AddWorkflowScheduler(
		this IServiceCollection services,
		Action<WorkflowSchedulerOptions>? configure = null,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		WorkflowSchedulerOptions options = new();
		configure?.Invoke(options);

		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.PollInterval, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.PollInterval, _maxTimerPeriod, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.LeaseDuration, TimeSpan.Zero, nameof(configure));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxStartsPerRound, nameof(configure));

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		SchedulerRegistration registration = new(key);
		if (services.Any(descriptor => descriptor.ServiceType == typeof(SchedulerRegistration) && registration.Equals(descriptor.ImplementationInstance)))
		{
			return services;
		}

		services.AddSingleton(registration);

		// Not AddHostedService, which keeps one registration of a type and would drop the schedulers of further keys.
		services.AddSingleton<IHostedService>(provider => new WorkflowSchedulerHostedService(
			provider.GetRequiredKeyedService<IWorkflowStore>(key),
			options,
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILoggerFactory>()?.CreateLogger<WorkflowSchedulerHostedService>()
				?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)
		{
			Meter = provider.GetService<IMeterFactory>()?.Create(WorkflowEngineMeter.Instance.Name, "V1") ?? WorkflowEngineMeter.Instance,
		});

		return services;
	}

	/// <summary>
	/// Registers a hosted service that asks a store to admit its waiting steps every
	/// <see cref="WorkflowLimitConstants.BackstopInterval"/>, for a host that serves a store to remote workers.
	/// </summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="serviceKey">
	/// When set, the <see cref="IWorkflowStore"/> to admit steps of is resolved as a keyed service under this key, for a
	/// host that serves several hubs. When <see langword="null"/>, it is resolved as an ordinary, non-keyed service.
	/// </param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A worker does this for its own store, so a host with a worker needs no call. A second call for the same
	/// <paramref name="serviceKey"/> registers nothing. Nothing runs for a store that does not implement
	/// <see cref="IWorkflowLimitStore"/>. The store is neither provisioned nor started here.
	/// </remarks>
	public static IServiceCollection AddWorkflowLimitBackstop(this IServiceCollection services, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		LimitBackstopRegistration registration = new(key);
		if (services.Any(descriptor => descriptor.ServiceType == typeof(LimitBackstopRegistration) && registration.Equals(descriptor.ImplementationInstance)))
		{
			return services;
		}

		services.AddSingleton(registration);

		// Not AddHostedService, which keeps one registration of a type and would drop the backstops of further keys.
		services.AddSingleton<IHostedService>(provider => new WorkflowLimitBackstopHostedService(
			provider.GetRequiredKeyedService<IWorkflowStore>(key),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILoggerFactory>()?.CreateLogger<WorkflowLimitBackstopHostedService>()
				?? (ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)
		{
			Meter = provider.GetService<IMeterFactory>()?.Create(WorkflowEngineMeter.Instance.Name, "V1") ?? WorkflowEngineMeter.Instance,
		});

		return services;
	}

	/// <summary>Marks that the limit backstop of one store is registered, so a second call can see it.</summary>
	/// <param name="ServiceKey">The store's service key, or <see langword="null"/> for the unkeyed store.</param>
	private sealed record LimitBackstopRegistration(string? ServiceKey);

	/// <summary>Marks that the scheduler of one store is registered, so a second call can see it.</summary>
	/// <param name="ServiceKey">The store's service key, or <see langword="null"/> for the unkeyed store.</param>
	private sealed record SchedulerRegistration(string? ServiceKey);

	/// <summary>Marks that the maintenance loop of one store is registered, so a second call can see it.</summary>
	/// <param name="ServiceKey">The store's service key, or <see langword="null"/> for the unkeyed store.</param>
	private sealed record MaintenanceRegistration(string? ServiceKey);
}
