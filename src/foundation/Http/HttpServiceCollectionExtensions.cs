// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// Provides extension methods for registering the generic Refit-based JSON HTTP client.
/// </summary>
/// <remarks>
/// <para>
/// This static class enables registration of the typed HTTP client interface <see cref="IJsonHttpClient"/>
/// with the dependency injection container using keyed services for multi-tenant or multi-configuration scenarios.
/// </para>
/// <para>
/// Key features:
/// <list type="bullet">
///   <item>Keyed service registration for multiple HTTP client configurations</item>
///   <item>Integration with <see cref="IHttpClientFactory"/> for connection pooling and resilience</item>
///   <item>Automatic Refit proxy generation for typed HTTP API clients</item>
///   <item>Support for custom <see cref="RefitSettings"/> including serializers and formatters</item>
///   <item>JSON serialization via System.Text.Json (default), without reflection</item>
/// </list>
/// </para>
/// <para>
/// Integration notes:
/// HTTP clients created via these methods integrate with the <see cref="IHttpClientFactory"/> infrastructure,
/// providing automatic connection pooling, handler lifetime management, and resilience patterns when combined
/// with Polly or similar libraries.
/// </para>
/// </remarks>
/// <seealso cref="IJsonHttpClient"/>
/// <seealso cref="IHttpClientFactory"/>
/// <seealso href="https://github.com/reactiveui/refit">Refit Documentation</seealso>
public static class HttpServiceCollectionExtensions
{
	/// <summary>
	/// Registers a keyed <see cref="IJsonHttpClient"/> instance with Refit-based HTTP API generation for JSON REST operations.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the HTTP client registration to.</param>
	/// <param name="serviceKey">The unique service key for identifying this HTTP client instance in keyed dependency injection scenarios.</param>
	/// <param name="httpClientName">The optional HTTP client name for <see cref="IHttpClientFactory"/> resolution. Defaults to <paramref name="serviceKey"/> if not provided.</param>
	/// <param name="settings">The optional <see cref="RefitSettings"/> for customizing Refit behavior, JSON serialization, and HTTP message handling.</param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="serviceKey"/> is <see langword="null"/>, empty, or contains only whitespace characters.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method registers a transient keyed service that creates <see cref="IJsonHttpClient"/> instances via Refit's
	/// <see cref="RestService.ForGenerated{T}(HttpClient, RefitSettings)"/> method. The underlying <see cref="HttpClient"/> is
	/// resolved from <see cref="IHttpClientFactory"/> using the specified or default client name.
	/// </para>
	/// <para>
	/// Usage scenarios:
	/// <list type="bullet">
	///   <item>Multi-tenant applications requiring separate HTTP client configurations per tenant</item>
	///   <item>Applications integrating with multiple external APIs with different authentication or retry policies</item>
	///   <item>Microservices needing isolated HTTP client pools for different downstream services</item>
	/// </list>
	/// </para>
	/// <para>
	/// Without <paramref name="settings"/> the client serializes with System.Text.Json and a source-generated context, so it works in a trimmed
	/// or native AOT application. That context describes <see cref="JsonNode"/>, <see cref="JsonObject"/>, <see cref="JsonArray"/>,
	/// <see cref="JsonValue"/> and <see cref="JsonDocument"/> only: a request or response of another type throws
	/// <see cref="NotSupportedException"/>. So does a body that is a single value, such as a <see cref="JsonValue"/> on its own; an object or an
	/// array can hold any value, and a response can be a single value.
	/// </para>
	/// <para>
	/// For types of your own, pass <paramref name="settings"/> made with <see cref="RefitSettings.ForJsonContext(JsonSerializerContext)"/> and a
	/// context that lists them. An application that is neither trimmed nor AOT compiled can use reflection instead: reference
	/// <c>Refit.Reflection</c>, call <c>ReflectionSupport.EnsureRegistered()</c> and pass settings that allow the reflection fallback. Settings that
	/// are passed are used as they are: without a JSON context and without that call, as with <c>new RefitSettings()</c>, no JSON body can be
	/// serialized at all.
	/// </para>
	/// <para>
	/// Once <c>ReflectionSupport.EnsureRegistered()</c> has run, which the HTTP step, HTTP activity and ServiceNow step and activity
	/// registrations also do, settings without a JSON context serialize by reflection: an enum is written and read only as a number, a
	/// number given as text is refused and a member typed as <see cref="object"/> is read as a <see cref="JsonElement"/>.
	/// </para>
	/// <para>
	/// Leading <c>/</c> characters of a path are removed before the call: <c>orders</c>, <c>/orders</c> and <c>//orders</c> are the same request,
	/// on the host of the base address. With the default <see cref="RefitSettings.UrlResolution"/> that is below the path of the base address.
	/// A client that Refit generates directly from <see cref="IJsonHttpClient"/> does not do this.
	/// </para>
	/// <para>
	/// A key that is already registered keeps its first registration, and with it the settings of that one.
	/// </para>
	/// <para>
	/// The named HTTP client is given <see cref="CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>: its log records name the method, the
	/// address and the status of a request and never a header, a query value or a body. That replaces the loggers the host added to the client
	/// earlier. This happens once for each client name. To keep the default records, call <c>AddDefaultLogger()</c> on the client builder
	/// after this method.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Register a JSON HTTP client for a specific tenant
	/// services.AddJsonHttpClient("TenantA", "TenantAHttpClient");
	///
	/// // Resolve and use the client
	/// var client = serviceProvider.GetRequiredKeyedService&lt;IJsonHttpClient&gt;("TenantA");
	/// var response = await client.GetAsync&lt;JsonObject&gt;("api/resource");
	///
	/// // With types of your own: [JsonSerializable(typeof(Order))] on a context of your own
	/// services.AddJsonHttpClient("Orders", settings: RefitSettings.ForJsonContext(OrderJsonContext.Default));
	/// </code>
	/// </example>
	public static IServiceCollection AddJsonHttpClient(
		this IServiceCollection serviceDescriptors,
		string serviceKey,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Ensure the service key is valid
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		if (string.IsNullOrWhiteSpace(httpClientName))
		{
			// Default HTTP client name to service key if not provided
			httpClientName = serviceKey;
		}

		// Refit builds no JSON type metadata by itself, and this library uses no reflection
		RefitSettings jsonSettings = settings ?? RefitSettings.ForJsonContext(JsonDomSerializerContext.Default);

		// The factory's own loggers keep header values in the state of their records and write the path; a client that a step or an activity
		// calls carries the caller's credentials. Once for each client name, so a host's opt-out of the safe logger stays.
		CoreHttpServiceCollectionExtensions.ApplySafeLoggingOnce(serviceDescriptors.AddHttpClient(httpClientName));

		// Register a keyed transient service for IJsonHttpClient using the service key
		serviceDescriptors.TryAddKeyedTransient<IJsonHttpClient>(serviceKey, (provider, _) =>
		{
			// Resolve the IHttpClientFactory from DI
			IHttpClientFactory httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();
			// Create an HttpClient instance using the resolved client name
			HttpClient httpClient = httpClientFactory.CreateClient(httpClientName);

			// The Refit client, behind the removal of the slashes its routes would double
			return new BelowBaseAddressJsonHttpClient(RestService.ForGenerated<IJsonHttpClient>(httpClient, jsonSettings));
		});

		// Return the service collection for method chaining
		return serviceDescriptors;
	}
}
