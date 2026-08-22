// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Data.Internal;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Extension methods for registering database activities in DTFx.
/// </summary>
/// <remarks>
/// Registers <see cref="IDatabaseActivities"/> implementations with DI container. Supports keyed and non-keyed service registrations for multi-tenant or multi-database scenarios.
/// </remarks>
/// <example>
/// <code>
/// // Register database activities with a service key for multi-tenant scenarios
/// builder.AddDatabaseActivities("TenantA");
/// 
/// // Register default database activities
/// builder.AddDatabaseActivities();
/// </code>
/// </example>
/// <seealso cref="IDurableTaskWorkerBuilder"/>
/// <seealso cref="IDatabaseActivities"/>
/// <seealso href="https://github.com/microsoft/durabletask">Durable Task Framework Documentation</seealso>
public static class DTFxActivitiesDataDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers database activities with the DTFx worker builder, enabling database operations within durable orchestrations.
	/// </summary>
	/// <param name="builder">The <see cref="IDurableTaskWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios, supporting multi-tenant or multi-database configurations.</param>
	/// <returns>The <see cref="IDurableTaskWorkerBuilder"/> for method chaining.</returns>
	/// <remarks>
	/// <para>
	/// This method enables seamless integration of database activities into a DTFx worker pipeline by:
	/// <list type="bullet">
	///   <item>Registering <see cref="IDatabaseActivities"/> implementations with dependency injection, supporting both keyed and non-keyed service registrations for multi-tenant or multi-database scenarios.</item>
	///   <item>Ensuring all activities annotated in the <see cref="IDatabaseActivities"/> interface are automatically discovered and registered with the worker builder for orchestration.</item>
	///   <item>Supporting advanced dependency resolution, including options monitoring, logging, and optional metrics instrumentation via <see cref="IMeterFactory"/>.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Usage scenarios:
	/// <list type="bullet">
	///   <item>Plugging in custom database activity implementations for different environments or tenants using service keys.</item>
	///   <item>Automating the registration of all annotated activities for streamlined orchestration development.</item>
	///   <item>Integrating with observability and configuration systems for robust, production-grade workflows.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Integration notes:
	/// <list type="bullet">
	///   <item>Requires the <see cref="IDurableTaskWorkerBuilder"/> and DI container to be properly configured.</item>
	///   <item>Relies on <see cref="IOptionsMonitor{TOptions}"/> or <see cref="IOptions{TOptions}"/> for configuration binding.</item>
	///   <item>Supports optional metrics via <see cref="IMeterFactory"/>, if available in the DI container.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Register database activities with a service key for multi-tenant scenarios
	/// builder.AddDatabaseActivities("TenantA");
	/// 
	/// // Register default database activities
	/// builder.AddDatabaseActivities();
	/// </code>
	/// </example>
	/// <seealso cref="IDurableTaskWorkerBuilder"/>
	/// <seealso cref="IDatabaseActivities"/>
	/// <seealso href="https://github.com/microsoft/durabletask">Durable Task Framework Documentation</seealso>
	public static IDurableTaskWorkerBuilder AddDatabaseActivities(
		this IDurableTaskWorkerBuilder builder,
		string? serviceKey = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			// Register a keyed transient for IDatabaseActivities using the provided serviceKey.
			builder.Services.TryAddKeyedTransient<IDatabaseActivities>(serviceKey, (a, _) =>
			{
				// Resolve options monitor for the specific service key
				IOptionsMonitor<DatabaseOptions> optionsSnap = a.GetRequiredService<IOptionsMonitor<DatabaseOptions>>();
				DatabaseOptions databaseOptions = optionsSnap.Get(serviceKey);
				// Resolve logger and optional meter factory
				ILogger<DatabaseActivities> logger = a.GetRequiredService<ILogger<DatabaseActivities>>();
				IMeterFactory? meterFactory = a.GetService<IMeterFactory>();
				// Instantiate DatabaseActivities with resolved dependencies
				return new DatabaseActivities(databaseOptions, logger, meterFactory);
			});
		}
		else
		{
			// Register a transient for IDatabaseActivities without a service key.
			builder.Services.TryAddTransient<IDatabaseActivities>(a =>
			{
				// Resolve options, logger, and optional meter factory
				IOptions<DatabaseOptions> databaseOptions = a.GetRequiredService<IOptions<DatabaseOptions>>();
				ILogger<DatabaseActivities> logger = a.GetRequiredService<ILogger<DatabaseActivities>>();
				IMeterFactory? meterFactory = a.GetService<IMeterFactory>();
				// Instantiate DatabaseActivities with resolved dependencies
				return new DatabaseActivities(databaseOptions.Value, logger, meterFactory);
			});
		}

		// Register all activities annotated in IDatabaseActivities interface for automatic discovery
		return builder.AddAnnotatedActivitiesFromInterface<IDatabaseActivities>(serviceKey);
	}
}
