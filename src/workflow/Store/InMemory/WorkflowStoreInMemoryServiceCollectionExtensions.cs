// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Registers the in-memory <see cref="IWorkflowStore"/> implementation in the dependency injection container.
/// </summary>
public static class WorkflowStoreInMemoryServiceCollectionExtensions
{
	/// <summary>
	/// Adds an in-memory <see cref="IWorkflowStore"/> for one task hub.
	/// </summary>
	/// <param name="services">The service collection to add the store to.</param>
	/// <param name="configureOptions">Sets the options of the store. <see cref="InMemoryWorkflowStoreOptions.HubName"/> is required.</param>
	/// <param name="serviceKey">
	/// The key of a keyed registration, which lets one process hold the stores of several hubs, or
	/// <see langword="null"/> or white space for the unkeyed one.
	/// </param>
	/// <returns>The same service collection, so that calls can be chained.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configureOptions"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Every store of one service provider works on the same data, kept per hub: a client and a worker registered for
	/// one hub see the same workflows, and two hubs never see each other's.
	/// </para>
	/// <para>
	/// The store takes its time from a registered <see cref="TimeProvider"/>, and from the system clock without one.
	/// </para>
	/// <para>
	/// The options are checked when the store is resolved: an empty hub name, or a lease duration or worker retention
	/// that is not positive, throws an <see cref="InvalidOperationException"/> that names the property.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// builder.Services.AddInMemoryWorkflowStore(options => options.HubName = "default");
	/// </code>
	/// </example>
	public static IServiceCollection AddInMemoryWorkflowStore(
		this IServiceCollection services,
		Action<InMemoryWorkflowStoreOptions> configureOptions,
		string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		// A null key is the unkeyed registration.
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;

		// Configure with a null name would configure every named instance.
		services.Configure(key ?? Options.DefaultName, configureOptions);
		services.TryAddSingleton<InMemoryWorkflowDatabase>();
		services.TryAddKeyedSingleton(key, (sp, _) => CreateStore(
			sp,
			key is null
				? sp.GetRequiredService<IOptions<InMemoryWorkflowStoreOptions>>().Value
				: sp.GetRequiredService<IOptionsMonitor<InMemoryWorkflowStoreOptions>>().Get(key)));
		services.TryAddKeyedSingleton<IWorkflowStore>(key, (sp, _) => sp.GetRequiredKeyedService<InMemoryWorkflowStore>(key));

		return services;
	}

	/// <summary>Builds a store, refusing options it cannot run with.</summary>
	private static InMemoryWorkflowStore CreateStore(IServiceProvider serviceProvider, InMemoryWorkflowStoreOptions options)
	{
		if (string.IsNullOrWhiteSpace(options.HubName))
		{
			throw new InvalidOperationException($"{nameof(InMemoryWorkflowStoreOptions)}.{nameof(options.HubName)} must not be empty.");
		}

		if (options.LeaseDuration <= TimeSpan.Zero)
		{
			throw new InvalidOperationException($"{nameof(InMemoryWorkflowStoreOptions)}.{nameof(options.LeaseDuration)} must be strictly positive.");
		}

		if (options.WorkerRetention <= TimeSpan.Zero)
		{
			throw new InvalidOperationException($"{nameof(InMemoryWorkflowStoreOptions)}.{nameof(options.WorkerRetention)} must be strictly positive.");
		}

		return new InMemoryWorkflowStore(options, serviceProvider.GetRequiredService<InMemoryWorkflowDatabase>(), serviceProvider.GetService<TimeProvider>());
	}
}
