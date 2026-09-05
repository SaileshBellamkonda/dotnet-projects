// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using GoldBull.ServiceNow.DTFx.Internal;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Extension methods for configuring ServiceNow ITSM activities in DTFx.
/// </summary>
/// <remarks>
/// <para>
/// Registers ServiceNow Table API and Import API activities with DTFx worker builder. Supports both default and keyed (multi-provider) scenarios.
/// </para>
/// <para>
/// The ServiceNow clients use no reflection by themselves. These registrations turn it on (<c>ReflectionSupport.EnsureRegistered()</c> of
/// <c>Refit.Reflection</c>) and, without settings, register the client with settings that fall back to it, so that <c>TReq</c> and <c>TResp</c> of the
/// activities may be any type of the host: camel case names, enums as camel case text, numbers also read from text and a value typed as
/// <see cref="object"/> read as a Boolean, a number, a date or a string where the JSON value is one. Reflection is not trim or Native AOT safe.
/// A client key that the host registered before keeps the settings of that registration.
/// </para>
/// </remarks>
public static class ServiceNowDTFxActivitiesDurableTaskWorkerBuilderExtensions
{
	/// <summary>The service key of the ServiceNow client when neither a client key nor an instance key is given.</summary>
	private const string DEFAULT_CLIENT_KEY = "ServiceNow";

	/// <summary>
	/// Registers <see cref="IServiceNowTableApiActivities"/> implementations with the DI container and adds annotated activities to the Durable Task Worker builder.
	/// Supports both transient and keyed registrations for multi-provider scenarios.
	/// </summary>
	/// <param name="builder">The durable task worker builder to configure. Must not be null.</param>
	/// <param name="serviceKey">Optional service key for registering multiple ServiceNow providers. If provided, registers a keyed transient; otherwise, registers a transient.</param>
	/// <param name="tableApiClientServiceKey">Optional service key for the ServiceNow Table API client. If not provided, defaults to <paramref name="serviceKey"/> when that is given, otherwise to "ServiceNow".</param>
	/// <param name="httpClientName">Optional HTTP client name for DI registration.</param>
	/// <param name="settings">Optional Refit settings for customizing HTTP client behavior and serialization. They are used as they are; without them the client
	/// serializes types of the host by reflection (see the class remarks).</param>
	/// <returns>The configured <see cref="IDurableTaskWorkerBuilder"/> with ServiceNow Table API activities and annotated activities registered.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
	public static IDurableTaskWorkerBuilder AddITSMServiceNowTableApiActivities(
		this IDurableTaskWorkerBuilder builder,
		string? serviceKey = null,
		string? tableApiClientServiceKey = null,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);

		// Determine the service key for the HTTP client registration
		string serviceKeyForHttpClient = ResolveClientKey(tableApiClientServiceKey, serviceKey);
		// Register the keyed ServiceNow Table API client from ServiceNow.Api.Client using the resolved service key and optional settings
		builder.Services.AddServiceNowTableApiClient(serviceKeyForHttpClient, httpClientName, ResolveSettings(settings));

		// If no serviceKey is provided, register as transient for default ServiceNow activities
		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<IServiceNowTableApiActivities>((provider) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTableApiActivities>? logger = provider.GetService<ILogger<ServiceNowTableApiActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowTableApiActivities with resolved dependencies
				return new ServiceNowTableApiActivities(serviceNowHttpClient, logger, meterFactory);
			});
		}
		else
		{
			// Register a keyed transient for IServiceNowTableApiActivities using the provided serviceKey
			builder.Services.TryAddKeyedTransient<IServiceNowTableApiActivities>(serviceKey, (provider, _) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTableApiActivities>? logger = provider.GetService<ILogger<ServiceNowTableApiActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowTableApiActivities with resolved dependencies
				return new ServiceNowTableApiActivities(serviceNowHttpClient, logger, meterFactory);
			});
		}

		// Register all activities annotated in IServiceNowTableApiActivities interface for automatic discovery
		return builder.AddAnnotatedActivitiesFromInterface<IServiceNowTableApiActivities>(serviceKey);
	}

	/// <summary>
	/// Registers <see cref="IServiceNowImportApiActivities"/> implementations with the DI container and adds annotated activities to the Durable Task Worker builder.
	/// Supports both transient and keyed registrations for multi-provider scenarios.
	/// </summary>
	/// <param name="builder">The durable task worker builder to configure. Must not be null.</param>
	/// <param name="serviceKey">Optional service key for registering multiple ServiceNow providers. If provided, registers a keyed transient; otherwise, registers a transient.</param>
	/// <param name="importApiClientServiceKey">Optional service key for the ServiceNow Import API client. If not provided, defaults to <paramref name="serviceKey"/> when that is given, otherwise to "ServiceNow".</param>
	/// <param name="httpClientName">Optional HTTP client name for DI registration.</param>
	/// <param name="settings">Optional Refit settings for customizing HTTP client behavior and serialization. They are used as they are; without them the client
	/// serializes types of the host by reflection (see the class remarks).</param>
	/// <returns>The configured <see cref="IDurableTaskWorkerBuilder"/> with ServiceNow Import API activities and annotated activities registered.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
	public static IDurableTaskWorkerBuilder AddITSMServiceNowImportApiActivities(this IDurableTaskWorkerBuilder builder,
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
			builder.Services.TryAddTransient<IServiceNowImportApiActivities>((provider) =>
			{
				// Resolve required ServiceNow Import API client using the resolved service key
				IServiceNowImportApiClient importApiClient = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowImportApiActivities>? logger = provider.GetService<ILogger<ServiceNowImportApiActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowImportApiActivities with resolved dependencies
				return new ServiceNowImportApiActivities(importApiClient, logger, meterFactory);
			});
		}
		else
		{
			// Register a keyed transient for IServiceNowImportApiActivities using the provided serviceKey
			builder.Services.TryAddKeyedTransient<IServiceNowImportApiActivities>(serviceKey, (provider, _) =>
			{
				// Resolve required ServiceNow Import API client using the resolved service key
				IServiceNowImportApiClient importApiClient = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowImportApiActivities>? logger = provider.GetService<ILogger<ServiceNowImportApiActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				// Instantiate ServiceNowImportApiActivities with resolved dependencies
				return new ServiceNowImportApiActivities(importApiClient, logger, meterFactory);
			});
		}

		// Register all activities annotated in IServiceNowImportApiActivities interface for automatic discovery
		return builder.AddAnnotatedActivitiesFromInterface<IServiceNowImportApiActivities>(serviceKey);
	}

	/// <summary>
	/// Registers the ServiceNow implementation of <see cref="ITicketDedupActivities"/> with the DI container and adds its annotated activities to the Durable Task Worker builder.
	/// Supports both transient and keyed registrations for multi-provider scenarios.
	/// </summary>
	/// <param name="builder">The durable task worker builder to configure. Must not be null.</param>
	/// <param name="serviceKey">Optional service key for registering multiple ServiceNow instances. If provided, registers a keyed transient and prefixes the activity names with the key; otherwise, registers a transient.</param>
	/// <param name="tableApiClientServiceKey">Optional service key for the ServiceNow Table API client. If not provided, defaults to <paramref name="serviceKey"/> when that is given, otherwise to "ServiceNow".</param>
	/// <param name="httpClientName">Optional HTTP client name for DI registration.</param>
	/// <param name="settings">Optional Refit settings for customizing HTTP client behavior and serialization. They are used as they are; without them the client
	/// serializes types of the host by reflection (see the class remarks).</param>
	/// <returns>The configured <see cref="IDurableTaskWorkerBuilder"/> with the ticket-dedup activities registered.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is null.</exception>
	/// <remarks>
	/// <para>
	/// The activities read tickets and update duplicates through the Table API client, so this method registers the same keyed client as
	/// <see cref="AddITSMServiceNowTableApiActivities"/>. Calling both methods with the same client key is safe: the client registration uses
	/// <c>TryAdd</c> and the transforming handler is added to the HTTP client only once.
	/// </para>
	/// <para>
	/// Register the orchestration with <see cref="ServiceNowDTFxDurableTaskWorkerBuilderExtensions.AddITSMTicketDedupOrchestration(IDurableTaskWorkerBuilder)"/>. Pass the same <paramref name="serviceKey"/> as
	/// <see cref="TicketDedupInputV1.ServiceKey"/> to route a run to this instance.
	/// </para>
	/// </remarks>
	public static IDurableTaskWorkerBuilder AddITSMServiceNowTicketDedupActivities(
		this IDurableTaskWorkerBuilder builder,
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

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			builder.Services.TryAddTransient<ITicketDedupActivities>((provider) =>
			{
				// Resolve required ServiceNow Table API client using the resolved service key
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				// Resolve optional logger and meter factory
				ILogger<ServiceNowTicketDedupActivities>? logger = provider.GetService<ILogger<ServiceNowTicketDedupActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new ServiceNowTicketDedupActivities(serviceNowHttpClient, provider.GetRequiredService<IJsonLogicEngine>(), logger, meterFactory);
			});
		}
		else
		{
			builder.Services.TryAddKeyedTransient<ITicketDedupActivities>(serviceKey, (provider, _) =>
			{
				IServiceNowTableApiClient serviceNowHttpClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(serviceKeyForHttpClient);
				ILogger<ServiceNowTicketDedupActivities>? logger = provider.GetService<ILogger<ServiceNowTicketDedupActivities>>();
				IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
				return new ServiceNowTicketDedupActivities(serviceNowHttpClient, provider.GetRequiredService<IJsonLogicEngine>(), logger, meterFactory);
			});
		}

		// Register all activities annotated in ITicketDedupActivities interface for automatic discovery
		return builder.AddAnnotatedActivitiesFromInterface<ITicketDedupActivities>(serviceKey);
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
		return RefitSettings.ForJsonContext(new ServiceNowActivitiesJsonSerializerContext(options), allowReflectionFallback: true);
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
