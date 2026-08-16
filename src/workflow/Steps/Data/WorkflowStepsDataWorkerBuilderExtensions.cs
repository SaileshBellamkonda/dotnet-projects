// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Data.Internal;

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Extension methods for registering database steps in Workflow.
/// </summary>
/// <remarks>
/// Registers <see cref="IDatabaseSteps"/> implementations with DI container. Supports keyed and non-keyed service registrations for multi-tenant or multi-database scenarios.
/// </remarks>
/// <example>
/// <code>
/// // Register database steps with a service key for multi-tenant scenarios
/// builder.AddDatabaseSteps("TenantA");
/// 
/// // Register default database steps
/// builder.AddDatabaseSteps();
/// </code>
/// </example>
/// <seealso cref="IWorkflowWorkerBuilder"/>
/// <seealso cref="IDatabaseSteps"/>
public static class WorkflowStepsDataWorkerBuilderExtensions
{
	/// <summary>
	/// Registers database steps with the Workflow worker builder, enabling database operations within durable workflows.
	/// </summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> instance to configure.</param>
	/// <param name="serviceKey">Optional service key for keyed dependency injection scenarios, supporting multi-tenant or multi-database configurations.</param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="OptionsValidationException">Thrown when the host starts and the <see cref="DatabaseOptions"/> of the registration have no <see cref="DatabaseOptions.ConnectionString"/> or no <see cref="DatabaseOptions.ProviderName"/>.</exception>
	/// <remarks>
	/// <para>
	/// The required <see cref="DatabaseOptions.ConnectionString"/> and <see cref="DatabaseOptions.ProviderName"/> of the options selected by <paramref name="serviceKey"/>
	/// are validated when the host starts (<c>ValidateOnStart</c>), so a missing value fails the start instead of the first step run. The default registration reads
	/// <see cref="IOptions{TOptions}"/>, whose value is computed once per container and is not reloaded; a keyed registration reads the current value of <see cref="IOptionsMonitor{TOptions}"/> for its key.
	/// </para>
	/// <para>
	/// This method enables seamless integration of database steps into a Workflow worker pipeline by:
	/// <list type="bullet">
	///   <item>Registering <see cref="IDatabaseSteps"/> implementations with dependency injection, supporting both keyed and non-keyed service registrations for multi-tenant or multi-database scenarios.</item>
	///   <item>Ensuring all steps annotated in the <see cref="IDatabaseSteps"/> interface are automatically discovered and registered with the worker builder for workflow.</item>
	///   <item>Supporting advanced dependency resolution, including options monitoring, logging, and optional metrics instrumentation via <see cref="IMeterFactory"/>.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Usage scenarios:
	/// <list type="bullet">
	///   <item>Plugging in custom database step implementations for different environments or tenants using service keys.</item>
	///   <item>Automating the registration of all annotated steps for streamlined workflow development.</item>
	///   <item>Integrating with observability and configuration systems for robust, production-grade workflows.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Integration notes:
	/// <list type="bullet">
	///   <item>Requires the <see cref="IWorkflowWorkerBuilder"/> and DI container to be properly configured.</item>
	///   <item>Relies on <see cref="IOptionsMonitor{TOptions}"/> or <see cref="IOptions{TOptions}"/> for configuration binding.</item>
	///   <item>Supports optional metrics via <see cref="IMeterFactory"/>, if available in the DI container.</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Register database steps with a service key for multi-tenant scenarios
	/// builder.AddDatabaseSteps("TenantA");
	/// 
	/// // Register default database steps
	/// builder.AddDatabaseSteps();
	/// </code>
	/// </example>
	/// <seealso cref="IWorkflowWorkerBuilder"/>
	/// <seealso cref="IDatabaseSteps"/>
	public static IWorkflowWorkerBuilder AddDatabaseSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		// The [Required] attributes are not evaluated by the options system itself: validate the same rules when the host starts.
		_ = builder.Services.AddOptions<DatabaseOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey)
			.Validate(static options => !string.IsNullOrWhiteSpace(options.ConnectionString), "DatabaseOptions.ConnectionString is required.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.ProviderName), "DatabaseOptions.ProviderName is required.")
			.ValidateOnStart();

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			// Register a keyed transient for IDatabaseSteps using the provided serviceKey.
			builder.Services.TryAddKeyedTransient<IDatabaseSteps>(serviceKey, (a, _) =>
			{
				// Resolve options monitor for the specific service key
				IOptionsMonitor<DatabaseOptions> optionsSnap = a.GetRequiredService<IOptionsMonitor<DatabaseOptions>>();
				DatabaseOptions databaseOptions = optionsSnap.Get(serviceKey);
				// Resolve logger and optional meter factory
				ILogger<DatabaseSteps> logger = a.GetRequiredService<ILogger<DatabaseSteps>>();
				IMeterFactory? meterFactory = a.GetService<IMeterFactory>();
				// Instantiate DatabaseSteps with resolved dependencies
				return new DatabaseSteps(databaseOptions, logger, meterFactory);
			});
		}
		else
		{
			// Register a transient for IDatabaseSteps without a service key.
			builder.Services.TryAddTransient<IDatabaseSteps>(a =>
			{
				// Resolve options, logger, and optional meter factory
				IOptions<DatabaseOptions> databaseOptions = a.GetRequiredService<IOptions<DatabaseOptions>>();
				ILogger<DatabaseSteps> logger = a.GetRequiredService<ILogger<DatabaseSteps>>();
				IMeterFactory? meterFactory = a.GetService<IMeterFactory>();
				// Instantiate DatabaseSteps with resolved dependencies
				return new DatabaseSteps(databaseOptions.Value, logger, meterFactory);
			});
		}

		// Register all steps annotated in IDatabaseSteps interface for automatic discovery
		return builder.AddAnnotatedStepsFromInterface<IDatabaseSteps>(serviceKey);
	}
}
