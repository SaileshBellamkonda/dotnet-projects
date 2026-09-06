// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using GoldBull.ServiceNow.Workflow.Internal;
using GoldBull.ServiceNow.Workflow.Workflows;

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Extension methods for configuring ServiceNow ITSM steps and the ITSM ticket-dedup workflow in Workflow.
/// </summary>
/// <remarks>
/// <para>
/// Registers ServiceNow Table API, Import API and ticket-dedup steps, and the ticket-dedup workflow, with the Workflow worker builder. Supports both default and keyed (multi-provider) scenarios.
/// </para>
/// <para>
/// The ServiceNow clients use no reflection by themselves. These registrations turn it on (<c>ReflectionSupport.EnsureRegistered()</c> of
/// <c>Refit.Reflection</c>) and, without settings, register the client with settings that fall back to it, so that <c>TReq</c> and <c>TResp</c> of the
/// steps may be any type of the host: camel case names, enums as camel case text, numbers also read from text and a value typed as
/// <see cref="object"/> read as a Boolean, a number, a date or a string where the JSON value is one. Reflection is not trim or Native AOT safe.
/// A client key that the host registered before keeps the settings of that registration.
/// </para>
/// </remarks>
public static class WorkflowStepsServiceNowWorkerBuilderExtensions
{
	/// <summary>The service key of the ServiceNow client when neither a client key nor an instance key is given.</summary>
	private const string DEFAULT_CLIENT_KEY = "ServiceNow";

	/// <summary>
	/// Registers <see cref="IServiceNowTableApiSteps"/> implementations with the DI container and adds annotated steps to the workflow worker builder.
	/// Supports both transient and keyed registrations for multi-provider scenarios.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure. Must not be null.</param>
	/// <param name="serviceKey">Optional service key for registering multiple ServiceNow providers. If provided, registers a keyed transient; otherwise, registers a transient.</param>
	/// <param name="tableApiClientServiceKey">Optional service key for the ServiceNow Table API client. If not provided, defaults to <paramref name="serviceKey"/> when that is given, otherwise to "ServiceNow".</param>
	/// <param name="httpClientName">Optional HTTP client name for DI registration.</param>
	/// <param name="settings">Optional Refit settings for customizing HTTP client behavior and serialization. They are used as they are; without them the client
	/// serializes types of the host by reflection (see the class remarks).</param>
	/// <returns>The configured <see cref="IWorkflowWorkerBuilder"/> with ServiceNow Table API steps and annotated steps registered.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
	public static IWorkflowWorkerBuilder AddITSMServiceNowTableApiSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null,
		string? tableApiClientServiceKey = null,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		// Determine the service key for the HTTP client registration
		string serviceKeyForHttpClient = ResolveClientKey(tableApiClientServiceKey, serviceKey);
		// Register the ServiceNow HTTP client with the infrastructure using the resolved service key and optional settings
		builder.Services.AddServiceNowTableApiClient(serviceKeyForHttpClient, httpClientName, ResolveSettings(settings));

		// If no serviceKey is provided, register as transient for default ServiceNow steps
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<IServiceNowTableApiSteps>((provider) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTableApiSteps>? logger = provider.GetService<ILogger<ServiceNowTableApiSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowTableApiSteps with resolved dependencies
				return new ServiceNowTableApiSteps(serviceNowHttpClient, logger, meterFactory);
			});
		}
		else
		{
			// Register a keyed transient for IServiceNowTableApiSteps using the provided serviceKey
			builder.Services.TryAddKeyedTransient<IServiceNowTableApiSteps>(serviceKey, (provider, _) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTableApiSteps>? logger = provider.GetService<ILogger<ServiceNowTableApiSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowTableApiSteps with resolved dependencies
				return new ServiceNowTableApiSteps(serviceNowHttpClient, logger, meterFactory);
			});
		}

		// Register all steps annotated in IServiceNowTableApiSteps interface for automatic discovery
		return builder.AddAnnotatedStepsFromInterface<IServiceNowTableApiSteps>(serviceKey);
	}

	/// <summary>
	/// Registers <see cref="IServiceNowImportApiSteps"/> implementations with the DI container and adds annotated steps to the workflow worker builder.
	/// Supports both transient and keyed registrations for multi-provider scenarios.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure. Must not be null.</param>
	/// <param name="serviceKey">Optional service key for registering multiple ServiceNow providers. If provided, registers a keyed transient; otherwise, registers a transient.</param>
	/// <param name="importApiClientServiceKey">Optional service key for the ServiceNow Import API client. If not provided, defaults to <paramref name="serviceKey"/> when that is given, otherwise to "ServiceNow".</param>
	/// <param name="httpClientName">Optional HTTP client name for DI registration.</param>
	/// <param name="settings">Optional Refit settings for customizing HTTP client behavior and serialization. They are used as they are; without them the client
	/// serializes types of the host by reflection (see the class remarks).</param>
	/// <returns>The configured <see cref="IWorkflowWorkerBuilder"/> with ServiceNow Import API steps and annotated steps registered.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
	public static IWorkflowWorkerBuilder AddITSMServiceNowImportApiSteps(this IWorkflowWorkerBuilder builder,
		string? serviceKey = null,
		string? importApiClientServiceKey = null,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		string serviceKeyForHttpClient = ResolveClientKey(importApiClientServiceKey, serviceKey);
		builder.Services.AddServiceNowImportApiClient(serviceKeyForHttpClient, httpClientName, ResolveSettings(settings));

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<IServiceNowImportApiSteps>((provider) =>
			{
				// Resolve required ServiceNow Import API client using the resolved service key
				IServiceNowImportApiClient importApiClient = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowImportApiSteps>? logger = provider.GetService<ILogger<ServiceNowImportApiSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowImportApiSteps with resolved dependencies
				return new ServiceNowImportApiSteps(importApiClient, logger, meterFactory);
			});
		}
		else
		{
			// Register a keyed transient for IServiceNowImportApiSteps using the provided serviceKey
			builder.Services.TryAddKeyedTransient<IServiceNowImportApiSteps>(serviceKey, (provider, _) =>
			{
				// Resolve required ServiceNow Import API client using the resolved service key
				IServiceNowImportApiClient importApiClient = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowImportApiSteps>? logger = provider.GetService<ILogger<ServiceNowImportApiSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowImportApiSteps with resolved dependencies
				return new ServiceNowImportApiSteps(importApiClient, logger, meterFactory);
			});
		}

		// Register all steps annotated in IServiceNowImportApiSteps interface for automatic discovery
		return builder.AddAnnotatedStepsFromInterface<IServiceNowImportApiSteps>(serviceKey);
	}

	/// <summary>
	/// Registers the default ticket-dedup workflow (<see cref="ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME"/>) with the worker.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure. Must not be null.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The workflow reaches the ITSM product only through <see cref="ITicketDedupSteps"/>. Register an implementation of it on the same worker, for example with
	/// <see cref="AddITSMServiceNowTicketDedupSteps"/>, once per ITSM instance (service key) that a <see cref="TicketDedupInputV1.ServiceKey"/> can name.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddITSMTicketDedupWorkflow(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.Services.AddJsonLogic();
		return builder.AddAnnotatedWorkflowsFrom(typeof(TicketDedupWorkflow));
	}

	/// <summary>
	/// Registers a ticket-dedup workflow that a consumer derived from <see cref="TicketDedupWorkflowBase{TInput}"/> with the worker.
	/// </summary>
	/// <typeparam name="TWorkflow">The workflow class. It must be concrete and carry its own <c>[Workflow]</c> attribute, with a name and version other than those of the default.</typeparam>
	/// <param name="builder">The workflow worker builder to configure. Must not be null.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <remarks>
	/// Call it instead of, or next to, <see cref="AddITSMTicketDedupWorkflow(IWorkflowWorkerBuilder)"/>. Both can be registered on one worker, because they have different names.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><typeparamref name="TWorkflow"/> is abstract, or does not carry a <c>[Workflow]</c> attribute itself. The base classes carry none on purpose, and
	/// an attribute inherited from a base class is not accepted, so a derived class that forgets its own cannot register under the name of its base.</exception>
	public static IWorkflowWorkerBuilder AddITSMTicketDedupWorkflow<TWorkflow>(this IWorkflowWorkerBuilder builder)
		where TWorkflow : WorkflowDefinition
	{
		ArgumentNullException.ThrowIfNull(builder);

		Type type = typeof(TWorkflow);
		if (type.IsAbstract)
		{
			throw new InvalidOperationException($"{type.Name} is abstract; register a concrete workflow class.");
		}

		// The attribute is read without inheritance on purpose: AddAnnotatedWorkflowsFrom would accept one inherited from a base class.
		if (type.GetCustomAttribute<WorkflowAttribute>(inherit: false) is null)
		{
			throw new InvalidOperationException($"{type.Name} must carry its own [Workflow] attribute with a name and version; the ticket-dedup base classes have none, and one inherited from a base class is not accepted.");
		}

		builder.Services.AddJsonLogic();
		return builder.AddAnnotatedWorkflowsFrom(type);
	}

	/// <summary>
	/// Registers the ServiceNow implementation of <see cref="ITicketDedupSteps"/> with the DI container and adds its annotated steps to the workflow worker builder.
	/// Supports both transient and keyed registrations for multi-provider scenarios.
	/// </summary>
	/// <param name="builder">The workflow worker builder to configure. Must not be null.</param>
	/// <param name="serviceKey">Optional service key for registering multiple ServiceNow instances. If provided, registers a keyed transient and prefixes the step names with the key; otherwise, registers a transient.</param>
	/// <param name="tableApiClientServiceKey">Optional service key for the ServiceNow Table API client. If not provided or blank, defaults to <paramref name="serviceKey"/> when that is given, otherwise to "ServiceNow".</param>
	/// <param name="httpClientName">Optional HTTP client name for DI registration.</param>
	/// <param name="settings">Optional Refit settings for customizing HTTP client behavior and serialization. They are used as they are; without them the client
	/// serializes types of the host by reflection (see the class remarks).</param>
	/// <returns>The configured <see cref="IWorkflowWorkerBuilder"/> with the ticket-dedup steps registered.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
	/// <remarks>
	/// <para>
	/// The steps read tickets and update duplicates through the Table API client, so this method registers the same keyed client as
	/// <see cref="AddITSMServiceNowTableApiSteps"/>. Calling both methods with the same client key is safe: the client registration uses
	/// <c>TryAdd</c> and the transforming handler is added to the HTTP client only once.
	/// </para>
	/// <para>
	/// Register the workflow with <see cref="AddITSMTicketDedupWorkflow(IWorkflowWorkerBuilder)"/>. Pass the same <paramref name="serviceKey"/> as
	/// <see cref="TicketDedupInputV1.ServiceKey"/> to route a run to this instance.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddITSMServiceNowTicketDedupSteps(
		this IWorkflowWorkerBuilder builder,
		string? serviceKey = null,
		string? tableApiClientServiceKey = null,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		// Determine the service key for the HTTP client registration, and register the shared Table API client under it
		string serviceKeyForHttpClient = ResolveClientKey(tableApiClientServiceKey, serviceKey);
		builder.Services.AddServiceNowTableApiClient(serviceKeyForHttpClient, httpClientName, ResolveSettings(settings));
		builder.Services.AddJsonLogic();

		// If no serviceKey is provided, register as transient for the default ServiceNow steps
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<ITicketDedupSteps>((provider) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTicketDedupSteps>? logger = provider.GetService<ILogger<ServiceNowTicketDedupSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowTicketDedupSteps with resolved dependencies
				return new ServiceNowTicketDedupSteps(serviceNowHttpClient, provider.GetRequiredService<IJsonLogicEngine>(), logger, meterFactory);
			});
		}
		else
		{
			// Register a keyed transient for ITicketDedupSteps using the provided serviceKey
			builder.Services.TryAddKeyedTransient<ITicketDedupSteps>(serviceKey, (provider, _) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTicketDedupSteps>? logger = provider.GetService<ILogger<ServiceNowTicketDedupSteps>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowTicketDedupSteps with resolved dependencies
				return new ServiceNowTicketDedupSteps(serviceNowHttpClient, provider.GetRequiredService<IJsonLogicEngine>(), logger, meterFactory);
			});
		}

		// Register all steps annotated in ITicketDedupSteps interface for automatic discovery
		return builder.AddAnnotatedStepsFromInterface<ITicketDedupSteps>(serviceKey);
	}

	/// <summary>
	/// Turns on the reflection support of <c>Refit</c> and gives the settings of the ServiceNow client to register.
	/// </summary>
	/// <param name="settings">The settings the caller passed, or <see langword="null"/>.</param>
	/// <returns><paramref name="settings"/> when given; otherwise settings with camel case names, enums as camel case text, numbers also read from text
	/// and a reflection fallback for every type that is not a JSON document.</returns>
	/// <remarks><c>Refit</c> builds no JSON type metadata by itself, for these settings or for those of a caller that name no JSON context.</remarks>
	private static RefitSettings ResolveSettings(RefitSettings? settings)
	{
		// Before the settings are built: the reflection fallback is composed into them right then
		ReflectionSupport.EnsureRegistered();
		if (settings is not null)
		{
			return settings;
		}

		JsonSerializerOptions options = SystemTextJsonContentSerializer.GetDefaultJsonSerializerOptions();
		options.AddReflectionConverters();
		options.NumberHandling = JsonNumberHandling.AllowReadingFromString;
		return RefitSettings.ForJsonContext(new ServiceNowStepsJsonSerializerContext(options), allowReflectionFallback: true);
	}

	/// <summary>
	/// Resolves the service key of the ServiceNow client an activity or step instance talks to.
	/// </summary>
	/// <param name="clientServiceKey">The key the caller passed for the client, or <see langword="null"/> or blank.</param>
	/// <param name="serviceKey">The key of the instance being registered, or <see langword="null"/> or blank for the default instance.</param>
	/// <returns>
	/// <paramref name="clientServiceKey"/> when it is given; otherwise <paramref name="serviceKey"/> when it is given, so that two keyed instances never share one client (the client is registered with
	/// <c>TryAdd</c>, so the second instance's HTTP client name and settings would be ignored); otherwise <c>"ServiceNow"</c>.
	/// </returns>
	private static string ResolveClientKey(string? clientServiceKey, string? serviceKey)
		=> !string.IsNullOrWhiteSpace(clientServiceKey) ? clientServiceKey : !string.IsNullOrWhiteSpace(serviceKey) ? serviceKey : DEFAULT_CLIENT_KEY;
}
