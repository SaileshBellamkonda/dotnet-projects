// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using GoldBull.DTFx.Activities.Http.Internal;

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Extension methods for registering JSON HTTP activities in DTFx.
/// </summary>
/// <remarks>
/// <para>
/// This static class extends <see cref="IDurableTaskWorkerBuilder"/> to enable seamless integration of HTTP-based activities
/// into DTFx orchestrations. It abstracts the complexity of HTTP client setup, activity registration, and dependency injection.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>Discovers and registers all <see cref="IJsonHttpActivities"/> implementations for use in orchestrations</item>
///   <item>Supports multiple keyed HTTP client configurations for different APIs or endpoints</item>
///   <item>Integrates with Refit for strongly-typed HTTP client generation and serialization</item>
///   <item>Allows flexible naming and configuration of HTTP clients via DI</item>
///   <item>Handles activity registration through reflection and attribute discovery</item>
///   <item>Ensures proper lifetime and resource management for HTTP clients and activities</item>
/// </list>
/// </para>
/// <para>
/// Usage scenarios:
/// <list type="number">
///   <item>Registering default or custom HTTP activities for DTFx workflows</item>
///   <item>Supporting multiple external APIs with distinct configurations</item>
///   <item>Enabling advanced serialization and error handling for HTTP activities</item>
/// </list>
/// </para>
/// <para>
/// Integration notes:
/// <list type="bullet">
///   <item>Relies on <see cref="IServiceCollection"/> for DI and service registration</item>
///   <item>Requires Refit and System.Text.Json for serialization</item>
///   <item>Activities must be annotated for automatic discovery</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Register JSON HTTP activities with default configuration
/// builder.AddJsonHttpActivities(&quot;api-client&quot;);
///
/// // Register with custom HTTP client and settings
/// builder.AddJsonHttpActivities(&quot;api-client&quot;,
///     httpClientName: &quot;external-api&quot;,
///     settings: RefitSettings.ForJsonContext(OrderJsonContext.Default)); // a source-generated context of your own
/// </code>
/// </example>
/// <seealso cref="IDurableTaskWorkerBuilder"/>
/// <seealso cref="IJsonHttpActivities"/>
/// <seealso cref="RefitSettings"/>
public static class DTFxActivitiesHttpDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers <see cref="IJsonHttpActivities"/> implementations with the dependency injection container and configures annotated activities for the Durable Task Worker.
	/// Enables HTTP-based activities in DTFx workflows with proper service registration and client configuration.
	/// </summary>
	/// <param name="builder">The <see cref="IDurableTaskWorkerBuilder"/> to configure with JSON HTTP activities.</param>
	/// <param name="serviceKey">
	/// The service key for keyed service registration, enabling multiple HTTP client configurations in the same application.
	/// Used to distinguish between different API clients or service endpoints.
	/// </param>
	/// <param name="jsonHttpClientServiceKey">
	/// Optional service key for the underlying HTTP client registration. If not provided, defaults to <paramref name="serviceKey"/>.
	/// Allows separation of HTTP client configuration from activity service registration.
	/// </param>
	/// <param name="httpClientName">
	/// Optional named HTTP client configuration to use. If not provided, uses the default HTTP client configuration.
	/// References a named client registered with <see cref="HttpClientFactoryServiceCollectionExtensions.AddHttpClient(IServiceCollection, string)"/>.
	/// </param>
	/// <param name="settings">
	/// Optional <see cref="RefitSettings"/> for customizing HTTP client behavior, serialization, and error handling.
	/// If not provided, the client serializes with System.Text.Json: camel case names, enums as camel case text, and reflection for the host's own types.
	/// Settings that are passed are used as they are.
	/// </param>
	/// <returns>
	/// The configured <see cref="IDurableTaskWorkerBuilder"/> with JSON HTTP activities, annotated activities, and HTTP client registrations.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>
	/// This method performs the following registrations:
	/// <list type="number">
	/// <item>Registers a generic JSON HTTP client with the specified service key</item>
	/// <item>Adds the JMESPath engine that evaluates the path expression of a request, with the functions the host registers</item>
	/// <item>Registers <see cref="IJsonHttpActivities"/> as a keyed transient service</item>
	/// <item>Discovers and registers all activities with DTFx attribute annotations</item>
	/// <item>Configures proper service lifetime management for HTTP resources</item>
	/// </list>
	/// <para>
	/// The registered activities can be used in DTFx orchestrations to make HTTP calls with automatic
	/// serialization, error handling, and retry logic.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Basic registration
	/// builder.AddJsonHttpActivities(&quot;external-api&quot;);
	///
	/// // Advanced configuration with custom settings
	/// RefitSettings refitSettings = RefitSettings.ForJsonContext(OrderJsonContext.Default);
	/// refitSettings.ExceptionFactory = (msg) => Task.FromResult&lt;Exception&gt;(new CustomApiException(msg));
	///
	/// builder.AddJsonHttpActivities(&quot;external-api&quot;,
	///     jsonHttpClientServiceKey: &quot;api-http-client&quot;,
	///     httpClientName: &quot;external-api-client&quot;,
	///     settings: refitSettings);
	/// </code>
	/// </example>
	/// <seealso cref="IJsonHttpActivities"/>
	/// <seealso cref="RefitSettings"/>
	/// <seealso cref="HttpClientFactoryServiceCollectionExtensions.AddHttpClient(IServiceCollection, string)"/>
	public static IDurableTaskWorkerBuilder AddJsonHttpActivities(
		this IDurableTaskWorkerBuilder builder,
		string serviceKey,
		string? jsonHttpClientServiceKey = null,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the builder argument is not null
		ArgumentNullException.ThrowIfNull(builder);
		// Ensure serviceKey is not null or whitespace
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		if (string.IsNullOrWhiteSpace(jsonHttpClientServiceKey))
		{
			// Default jsonHttpClientServiceKey to serviceKey if not provided
			jsonHttpClientServiceKey = serviceKey;
		}

		// Refit builds no JSON type metadata by itself: this lets it use reflection, for the settings below and for a caller's own
		ReflectionSupport.EnsureRegistered();
		builder.Services.AddJsonHttpClient(jsonHttpClientServiceKey, httpClientName, settings ?? CreateDefaultSettings());
		// The engine evaluates a request's path expression; a function the host registers with AddJmesPathFunction joins it
		builder.Services.AddJmesPath();

		// Register a keyed transient for IJsonHttpActivities using the provided serviceKey
		builder.Services.TryAddKeyedTransient<IJsonHttpActivities>(serviceKey, (provider, _) =>
		{
			// Resolve required HTTP client using the service key
			IJsonHttpClient httpClient = provider.GetRequiredKeyedService<IJsonHttpClient>(jsonHttpClientServiceKey);
			// Resolve the JMESPath engine, and the optional logger and meter factory
			IJmesPathEngine jmesPathEngine = provider.GetRequiredService<IJmesPathEngine>();
			ILogger<JsonHttpActivities>? logger = provider.GetService<ILogger<JsonHttpActivities>>();
			IMeterFactory? meterFactory = provider.GetService<IMeterFactory>();
			// Instantiate JsonHttpActivities with resolved dependencies
			return new JsonHttpActivities(httpClient, jmesPathEngine, logger, meterFactory);
		});

		// Register all activities annotated in IJsonHttpActivities interface for automatic discovery
		return builder.AddAnnotatedActivitiesFromInterface<IJsonHttpActivities>(serviceKey);
	}

	/// <summary>
	/// Creates the settings of a client that is given none. <c>ReflectionSupport.EnsureRegistered()</c> must have run.
	/// </summary>
	/// <returns>Settings with camel case names, enums as camel case text, numbers also read from text, a member typed as <see cref="object"/> read as
	/// a number, a string or a Boolean where the JSON value is one, and reflection for every type the context does not list.</returns>
	private static RefitSettings CreateDefaultSettings()
	{
		JsonSerializerOptions options = new(JsonSerializerDefaults.Web);
		options.AddReflectionConverters();
		return RefitSettings.ForJsonContext(new HttpActivitiesJsonSerializerContext(options), allowReflectionFallback: true);
	}
}
