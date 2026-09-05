// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using GoldBull.ServiceNow.Api.Client.Internal;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register ServiceNow HTTP clients.
/// </summary>
/// <remarks>
/// <para>
/// Registers keyed ServiceNow Table and Import API clients using Refit and <see cref="IHttpClientFactory"/>. Supports multi-instance scenarios with unique DI keys.
/// </para>
/// <para>
/// Every registration also adds a retry-only resilience handler to its named <see cref="HttpClient"/>. Refit never retries, so without it a ServiceNow 429 or 503 surfaces straight to the caller. The handler is installed once per HTTP client name: Table, Import, Attachment and unified clients that share a name share one retry layer, so the attempts never multiply.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>Safe requests (GET, HEAD, OPTIONS) are retried on <see cref="HttpRequestException"/>, 408, 429 and 5xx.</item>
///   <item>Other requests (POST, PUT, PATCH, DELETE) are retried on 429 only. A 429 means ServiceNow rejected the call before processing it; after a 5xx or a transport failure the call may have taken effect, so an Import Set POST is never replayed after one. This rule holds for any options a host configures.</item>
///   <item>Defaults: 3 retries after the first attempt, exponential backoff with jitter, a 2 second base delay, and the <c>Retry-After</c> header honoured. <c>MaxDelay</c> (30 seconds) caps every delay, including <c>Retry-After</c>.</item>
///   <item>When the retries run out, the caller receives the last response (an <see cref="ApiResponse{T}"/> carrying the 503, not an exception); a transport failure is reported the way Refit reports it without retries, in <see cref="ApiResponse{T}.Error"/>.</item>
///   <item>The delays and attempts happen inside one <see cref="HttpClient.SendAsync(HttpRequestMessage)"/> call, so <see cref="HttpClient.Timeout"/> bounds the whole sequence. Raise it for clients that wait out long <c>Retry-After</c> values.</item>
/// </list>
/// </para>
/// <para>
/// The handler is deliberately not the standard resilience pipeline: its 10 second attempt timeout, 30 second total timeout and circuit breaker would change every existing ServiceNow call, including large imports and attachment uploads. Do not add another retry or resilience handler to the same named client; it would stack with this one and multiply the attempts.
/// </para>
/// <para>
/// To tune the retries, configure the <see cref="Microsoft.Extensions.Http.Resilience.HttpRetryStrategyOptions"/> whose name equals the effective HTTP client name: the <c>httpClientName</c> argument, or the <c>serviceKey</c> when it is omitted. The options may be configured before or after the registration. The ServiceNow rules above are applied on top of the final values, so a custom <c>ShouldHandle</c> can only narrow what is retried, and a <c>ShouldHandle</c> that returns <see langword="false"/> disables the retries for that client.
/// </para>
/// <para>
/// <b>JSON types.</b> The libraries use no reflection. A client registered without settings sends and reads the types that
/// <see cref="ServiceNowJsonSerializerContext"/> lists: the types of this library, dictionaries, <c>System.Text.Json.Nodes</c> documents,
/// <see cref="JsonElement"/> and the common value types, which are also what a value of an <c>IDictionary&lt;string, object&gt;</c> record may be.
/// Any other type, as <c>TReq</c>, as <c>TResp</c> or as such a value, fails with a <see cref="NotSupportedException"/>: thrown for <c>TReq</c>,
/// and inside <see cref="ApiResponse{T}.Error"/> for <c>TResp</c> and for a value of a record, whose request is then not sent.
/// </para>
/// <para>
/// For types of your own, pass <c>settings</c> with a source-generated context that lists them. Settings that are passed replace the default
/// ones entirely, so combine your context with <see cref="ServiceNowJsonSerializerContext"/> (see the example), or list the types of this
/// library that you use in your own context. Such settings also drop the converters of the default ones: a value typed as <see cref="object"/>
/// is read as a <see cref="JsonElement"/>, and an enum of your own is a number unless your context sets <c>UseStringEnumConverter</c>.
/// An application that is neither trimmed nor AOT compiled can use reflection instead: reference <c>Refit.Reflection</c>, call
/// <c>ReflectionSupport.EnsureRegistered()</c> and pass settings that allow the reflection fallback. The Durable Task and workflow ServiceNow
/// registrations do that for you; a key that is already registered keeps its first registration, and with it the settings of that one.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Types of your own: [JsonSerializable(typeof(Incident))] and [JsonSerializable(typeof(IEnumerable&lt;Incident&gt;))] on MyJsonContext
/// JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
/// {
///     TypeInfoResolver = JsonTypeInfoResolver.Combine(MyJsonContext.Default, ServiceNowJsonSerializerContext.Default)
/// };
/// services.AddServiceNowTableApiClient("sn-incidents", settings: new RefitSettings(new SystemTextJsonContentSerializer(options)));
///
/// services.AddServiceNowTableApiClient("sn-prod");
/// // Options are named after the HTTP client; here the service key, because no httpClientName was given.
/// services.Configure&lt;HttpRetryStrategyOptions&gt;("sn-prod", options =&gt;
/// {
///     options.MaxRetryAttempts = 5;
///     options.Delay = TimeSpan.FromSeconds(1);
///     options.MaxDelay = TimeSpan.FromSeconds(10);
/// });
/// </code>
/// </example>
/// <seealso cref="IServiceNowTableApiClient"/>
/// <seealso cref="IServiceNowImportApiClient"/>
/// <seealso cref="IServiceNowAttachmentApiClient"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/http-client-factory">HttpClientFactory in .NET</seealso>
public static class ServiceNowServiceCollectionExtensions
{
	/// <summary>
	/// Registers a keyed <see cref="IServiceNowApiClient"/> for ServiceNow API integration using Refit and <see cref="IHttpClientFactory"/>.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to which the HTTP client and handlers are added.</param>
	/// <param name="serviceKey">A unique, non-empty key identifying this ServiceNow API client instance for DI and <see cref="HttpClient"/> resolution.</param>
	/// <param name="httpClientName">Optional name for the underlying <see cref="HttpClient"/>; if not specified, defaults to <paramref name="serviceKey"/>.</param>
	/// <param name="settings">Optional <see cref="RefitSettings"/> for customizing serialization, error handling, or HTTP pipeline behavior. Required for JSON
	/// types of your own: see the class remarks.</param>
	/// <returns>The updated <see cref="IServiceCollection"/> for fluent chaining.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// Registers a keyed <c>ServiceNowTransformingHandler</c> and configures the HTTP pipeline for the named client.
	/// The unified <see cref="IServiceNowApiClient"/> provides access to Table, Import Set, and Attachment API operations through a single registered instance.
	/// </para>
	/// <para>
	/// Transient failures are retried by a resilience handler installed once per HTTP client name, so registrations that share a name do not stack retry layers.
	/// Safe requests (GET, HEAD, OPTIONS) are retried on <see cref="HttpRequestException"/>, 408, 429 and 5xx; other methods (POST, PUT, PATCH, DELETE) are retried on 429 only, so a create or import is never replayed after a 5xx.
	/// By default a request is retried up to 3 times with exponential backoff, jitter and a 2 second base delay, honouring <c>Retry-After</c>, and no delay exceeds 30 seconds; when the retries run out the caller receives the last response.
	/// Tune or disable the retries through the <see cref="Microsoft.Extensions.Http.Resilience.HttpRetryStrategyOptions"/> named after the effective HTTP client name (see the class remarks), and do not add another retry or resilience handler to the same named client: the layers would multiply the attempts.
	/// The named client also gets <see cref="GoldBull.Http.CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>, once per name: its log records name the method, the address and the status of each attempt, and never a header or a query value. That replaces the loggers a host added to the client earlier; call <c>AddDefaultLogger()</c> on the client's builder afterwards to keep the default records.
	/// </para>
	/// </remarks>
	/// <seealso cref="IServiceNowApiClient"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/http-client-factory">HttpClientFactory in .NET</seealso>
	public static IServiceCollection AddServiceNowApiClient(
		this IServiceCollection serviceDescriptors,
		string serviceKey,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Validate serviceKey
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		// Use serviceKey as default HttpClient name if not provided
		if (string.IsNullOrWhiteSpace(httpClientName))
		{
			httpClientName = serviceKey;
		}

		serviceDescriptors.TryAddKeyedTransient<ServiceNowTransformingHandler>(serviceKey);

		serviceDescriptors.Configure<HttpClientFactoryOptions>(httpClientName,
			options => options.HttpMessageHandlerBuilderActions.Add(b =>
			{
				if (!b.AdditionalHandlers.Any(h => h.GetType() == typeof(ServiceNowTransformingHandler)))
				{
					b.AdditionalHandlers.Add(b.Services.GetRequiredKeyedService<ServiceNowTransformingHandler>(serviceKey));
				}
			}));

		// Retry transient failures on the named HttpClient, installed once per client name even when several of these
		// registrations share it (rules and options: ServiceNowHttpRetry)
		ServiceNowHttpRetry.Add(serviceDescriptors, httpClientName);

		// Refit builds no JSON type metadata by itself, and this library uses no reflection
		RefitSettings clientSettings = settings ?? CreateDefaultSettings();

		// Register a keyed, transient ServiceNow API client
		serviceDescriptors.TryAddKeyedTransient(serviceKey, (provider, _) =>
		{
			// Get IHttpClientFactory from DI
			IHttpClientFactory httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();
			// Create HttpClient for this key/name
			HttpClient httpClient = httpClientFactory.CreateClient(httpClientName);
			// Create Refit client
			return RestService.ForGenerated<IServiceNowApiClient>(httpClient, clientSettings);
		});

		return serviceDescriptors;
	}

	/// <summary>
	/// Registers a keyed <see cref="IServiceNowAttachmentApiClient"/> for ServiceNow Attachment API integration using Refit and <see cref="IHttpClientFactory"/>.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to which the HTTP client and handlers are added.</param>
	/// <param name="serviceKey">A unique, non-empty key identifying this ServiceNow Attachment API client instance for DI and <see cref="HttpClient"/> resolution.</param>
	/// <param name="httpClientName">Optional name for the underlying <see cref="HttpClient"/>; if not specified, defaults to <paramref name="serviceKey"/>.</param>
	/// <param name="settings">Optional <see cref="RefitSettings"/> for customizing serialization, error handling, or HTTP pipeline behavior. Required for JSON
	/// types of your own: see the class remarks.</param>
	/// <returns>The updated <see cref="IServiceCollection"/> for fluent chaining.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// Registers a keyed <c>ServiceNowTransformingHandler</c> and configures the HTTP pipeline for the named client.
	/// Supports both multipart form data and raw binary stream attachment upload operations.
	/// </para>
	/// <para>
	/// Transient failures are retried by a resilience handler installed once per HTTP client name, so registrations that share a name do not stack retry layers.
	/// Safe requests (GET, HEAD, OPTIONS) are retried on <see cref="HttpRequestException"/>, 408, 429 and 5xx; other methods (POST, PUT, PATCH, DELETE) are retried on 429 only, so a create or import is never replayed after a 5xx.
	/// By default a request is retried up to 3 times with exponential backoff, jitter and a 2 second base delay, honouring <c>Retry-After</c>, and no delay exceeds 30 seconds; when the retries run out the caller receives the last response.
	/// Tune or disable the retries through the <see cref="Microsoft.Extensions.Http.Resilience.HttpRetryStrategyOptions"/> named after the effective HTTP client name (see the class remarks), and do not add another retry or resilience handler to the same named client: the layers would multiply the attempts.
	/// The named client also gets <see cref="GoldBull.Http.CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>, once per name: its log records name the method, the address and the status of each attempt, and never a header or a query value. That replaces the loggers a host added to the client earlier; call <c>AddDefaultLogger()</c> on the client's builder afterwards to keep the default records.
	/// </para>
	/// </remarks>
	/// <seealso cref="IServiceNowAttachmentApiClient"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/http-client-factory">HttpClientFactory in .NET</seealso>
	public static IServiceCollection AddServiceNowAttachmentApiClient(
		this IServiceCollection serviceDescriptors,
		string serviceKey,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Validate serviceKey
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		// Use serviceKey as default HttpClient name if not provided
		if (string.IsNullOrWhiteSpace(httpClientName))
		{
			httpClientName = serviceKey;
		}

		serviceDescriptors.TryAddKeyedTransient<ServiceNowTransformingHandler>(serviceKey);

		serviceDescriptors.Configure<HttpClientFactoryOptions>(httpClientName,
			options => options.HttpMessageHandlerBuilderActions.Add(b =>
			{
				if (!b.AdditionalHandlers.Any(h => h.GetType() == typeof(ServiceNowTransformingHandler)))
				{
					b.AdditionalHandlers.Add(b.Services.GetRequiredKeyedService<ServiceNowTransformingHandler>(serviceKey));
				}
			}));

		// Retry transient failures on the named HttpClient, installed once per client name even when several of these
		// registrations share it (rules and options: ServiceNowHttpRetry)
		ServiceNowHttpRetry.Add(serviceDescriptors, httpClientName);

		// Refit builds no JSON type metadata by itself, and this library uses no reflection
		RefitSettings clientSettings = settings ?? CreateDefaultSettings();

		// Register a keyed, transient ServiceNow Attachment API client
		serviceDescriptors.TryAddKeyedTransient(serviceKey, (provider, _) =>
		{
			// Get IHttpClientFactory from DI
			IHttpClientFactory httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();
			// Create HttpClient for this key/name
			HttpClient httpClient = httpClientFactory.CreateClient(httpClientName);
			// Create Refit client
			return RestService.ForGenerated<IServiceNowAttachmentApiClient>(httpClient, clientSettings);
		});

		return serviceDescriptors;
	}

	/// <summary>
	/// Registers a keyed <see cref="IServiceNowTableApiClient"/> for ServiceNow Table API integration using Refit and <see cref="IHttpClientFactory"/>.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to which the HTTP client and handlers are added.</param>
	/// <param name="serviceKey">A unique, non-empty key identifying this ServiceNow Table API client instance for DI and <see cref="HttpClient"/> resolution.</param>
	/// <param name="httpClientName">Optional name for the underlying <see cref="HttpClient"/>; if not specified, defaults to <paramref name="serviceKey"/>.</param>
	/// <param name="settings">Optional <see cref="RefitSettings"/> for customizing serialization, error handling, or HTTP pipeline behavior. Required for JSON
	/// types of your own: see the class remarks.</param>
	/// <returns>The updated <see cref="IServiceCollection"/> for fluent chaining.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// This method enables registration of multiple, independently configured ServiceNow Table API clients in the DI container, each accessible by a unique key. It configures a keyed <c>ServiceNowTransformingHandler</c> for request/response transformation and ensures that each client instance can be customized for authentication, logging, or endpoint-specific behavior.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Supports multi-tenant or multi-environment ServiceNow integration scenarios.</item>
	///   <item>Allows per-client customization of HTTP pipeline and Refit serialization.</item>
	///   <item>Ensures strong typing and compile-time safety for ServiceNow Table API operations.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Usage notes:
	/// <list type="bullet">
	///   <item>Consumers should inject <see cref="IServiceNowTableApiClient"/> using the appropriate DI key.</item>
	///   <item>Custom handlers (e.g., for authentication or transformation) can be registered per client via the DI key.</item>
	///   <item>Refit settings may be used to control JSON serialization, error handling, or request formatting.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Transient failures are retried by a resilience handler installed once per HTTP client name, so registrations that share a name do not stack retry layers.
	/// Safe requests (GET, HEAD, OPTIONS) are retried on <see cref="HttpRequestException"/>, 408, 429 and 5xx; other methods (POST, PUT, PATCH, DELETE) are retried on 429 only, so a create or import is never replayed after a 5xx.
	/// By default a request is retried up to 3 times with exponential backoff, jitter and a 2 second base delay, honouring <c>Retry-After</c>, and no delay exceeds 30 seconds; when the retries run out the caller receives the last response.
	/// Tune or disable the retries through the <see cref="Microsoft.Extensions.Http.Resilience.HttpRetryStrategyOptions"/> named after the effective HTTP client name (see the class remarks), and do not add another retry or resilience handler to the same named client: the layers would multiply the attempts.
	/// The named client also gets <see cref="GoldBull.Http.CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>, once per name: its log records name the method, the address and the status of each attempt, and never a header or a query value. That replaces the loggers a host added to the client earlier; call <c>AddDefaultLogger()</c> on the client's builder afterwards to keep the default records.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Register a ServiceNow Table API client for the "prod" instance
	/// services.AddServiceNowTableApiClient("sn-prod", settings: prodSettings);
	/// // Inject by key
	/// public class Consumer {
	///     public Consumer([FromKeyedServices("sn-prod")] IServiceNowTableApiClient client) { ... }
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowTableApiClient"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/http-client-factory">HttpClientFactory in .NET</seealso>
	public static IServiceCollection AddServiceNowTableApiClient(
		this IServiceCollection serviceDescriptors,
		string serviceKey,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Validate serviceKey
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		// Use serviceKey as default HttpClient name if not provided
		if (string.IsNullOrWhiteSpace(httpClientName))
		{
			httpClientName = serviceKey;
		}

		serviceDescriptors.TryAddKeyedTransient<ServiceNowTransformingHandler>(serviceKey);

		serviceDescriptors.Configure<HttpClientFactoryOptions>(httpClientName,
			options => options.HttpMessageHandlerBuilderActions.Add(b =>
			{
				if (!b.AdditionalHandlers.Any(h => h.GetType() == typeof(ServiceNowTransformingHandler)))
				{
					b.AdditionalHandlers.Add(b.Services.GetRequiredKeyedService<ServiceNowTransformingHandler>(serviceKey));
				}
			}));

		// Retry transient failures on the named HttpClient, installed once per client name even when several of these
		// registrations share it (rules and options: ServiceNowHttpRetry)
		ServiceNowHttpRetry.Add(serviceDescriptors, httpClientName);

		// Refit builds no JSON type metadata by itself, and this library uses no reflection
		RefitSettings clientSettings = settings ?? CreateDefaultSettings();

		// Register a keyed, transient ServiceNow Table API client
		serviceDescriptors.TryAddKeyedTransient(serviceKey, (provider, _) =>
		{
			// Get IHttpClientFactory from DI
			IHttpClientFactory httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();
			// Create HttpClient for this key/name
			HttpClient httpClient = httpClientFactory.CreateClient(httpClientName);
			// Create Refit client
			return RestService.ForGenerated<IServiceNowTableApiClient>(httpClient, clientSettings);
		});

		return serviceDescriptors;
	}

	/// <summary>
	/// Registers a keyed <see cref="IServiceNowImportApiClient"/> for ServiceNow Import API integration using Refit and <see cref="IHttpClientFactory"/>.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to which the HTTP client is added.</param>
	/// <param name="serviceKey">A unique, non-empty key identifying this ServiceNow Import API client instance for DI and <see cref="HttpClient"/> resolution.</param>
	/// <param name="httpClientName">Optional name for the underlying <see cref="HttpClient"/>; if not specified, defaults to <paramref name="serviceKey"/>.</param>
	/// <param name="settings">Optional <see cref="RefitSettings"/> for customizing serialization, error handling, or HTTP pipeline behavior. Required for JSON
	/// types of your own: see the class remarks.</param>
	/// <returns>The updated <see cref="IServiceCollection"/> for fluent chaining.</returns>
	/// <exception cref="ArgumentException">Thrown if <paramref name="serviceKey"/> is <see langword="null"/> or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// This method enables registration of multiple, independently configured ServiceNow Import API clients in the DI container, each accessible by a unique key. It supports advanced scenarios such as multi-tenant, multi-environment, or per-endpoint ServiceNow integration, and allows for custom configuration of HTTP pipeline and Refit serialization per client instance.
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Supports registration of multiple ServiceNow Import API clients for different ServiceNow instances or use cases.</item>
	///   <item>Allows per-client customization of HTTP pipeline and Refit serialization.</item>
	///   <item>Ensures strong typing and compile-time safety for ServiceNow Import API operations.</item>
	/// </list>
	/// </para>
	/// <para>
	/// Usage notes:
	/// <list type="bullet">
	///   <item>Consumers should inject <see cref="IServiceNowImportApiClient"/> using the appropriate DI key.</item>
	///   <item>Refit settings may be used to control JSON serialization, error handling, or request formatting.</item>
	///   <item>Custom handlers can be registered per client if needed for authentication or transformation.</item>
	/// </list>
	/// </para>
	/// <para>
	/// This method does not register the <c>ServiceNowTransformingHandler</c>. A Table, unified or Attachment registration under the same HTTP
	/// client name adds that handler to the client, and the calls of the import client then pass through it too.
	/// </para>
	/// <para>
	/// Transient failures are retried by a resilience handler installed once per HTTP client name, so registrations that share a name do not stack retry layers.
	/// Safe requests (GET, HEAD, OPTIONS) are retried on <see cref="HttpRequestException"/>, 408, 429 and 5xx; other methods (POST, PUT, PATCH, DELETE) are retried on 429 only, so a create or import is never replayed after a 5xx.
	/// By default a request is retried up to 3 times with exponential backoff, jitter and a 2 second base delay, honouring <c>Retry-After</c>, and no delay exceeds 30 seconds; when the retries run out the caller receives the last response.
	/// Tune or disable the retries through the <see cref="Microsoft.Extensions.Http.Resilience.HttpRetryStrategyOptions"/> named after the effective HTTP client name (see the class remarks), and do not add another retry or resilience handler to the same named client: the layers would multiply the attempts.
	/// The named client also gets <see cref="GoldBull.Http.CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/>, once per name: its log records name the method, the address and the status of each attempt, and never a header or a query value. That replaces the loggers a host added to the client earlier; call <c>AddDefaultLogger()</c> on the client's builder afterwards to keep the default records.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Register a ServiceNow Import API client for the "sandbox" instance
	/// services.AddServiceNowImportApiClient("sn-sandbox", settings: sandboxSettings);
	/// // Inject by key
	/// public class ImportConsumer {
	///     public ImportConsumer([FromKeyedServices("sn-sandbox")] IServiceNowImportApiClient client) { ... }
	/// }
	/// </code>
	/// </example>
	/// <seealso cref="IServiceNowImportApiClient"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/http-client-factory">HttpClientFactory in .NET</seealso>
	public static IServiceCollection AddServiceNowImportApiClient(this IServiceCollection serviceDescriptors,
		string serviceKey,
		string? httpClientName = null,
		RefitSettings? settings = null)
	{
		// Validate serviceKey
		ArgumentException.ThrowIfNullOrWhiteSpace(serviceKey);

		// Use serviceKey as default HttpClient name if not provided
		if (string.IsNullOrWhiteSpace(httpClientName))
		{
			httpClientName = serviceKey;
		}

		// Retry transient failures on the named HttpClient, installed once per client name even when several of these
		// registrations share it (rules and options: ServiceNowHttpRetry)
		ServiceNowHttpRetry.Add(serviceDescriptors, httpClientName);

		// Refit builds no JSON type metadata by itself, and this library uses no reflection
		RefitSettings clientSettings = settings ?? CreateDefaultSettings();

		// Register a keyed, transient ServiceNow Import API client
		serviceDescriptors.TryAddKeyedTransient(serviceKey, (provider, _) =>
		{
			// Get IHttpClientFactory from DI
			IHttpClientFactory httpClientFactory = provider.GetRequiredService<IHttpClientFactory>();
			// Create HttpClient for this key/name
			HttpClient httpClient = httpClientFactory.CreateClient(httpClientName);
			// Create Refit client
			return RestService.ForGenerated<IServiceNowImportApiClient>(httpClient, clientSettings);
		});

		return serviceDescriptors;
	}

	/// <summary>
	/// Creates the settings of a registration that is given none.
	/// </summary>
	/// <returns>Settings whose serializer knows the types of <see cref="ServiceNowJsonSerializerContext"/> and no others: camel case names,
	/// <see cref="ServiceNowEnums.DisplayValuePreference"/> as camel case text, numbers also read from text, and a value typed as
	/// <see cref="object"/> read as a Boolean, a number, a date or a string where the JSON value is one.</returns>
	private static RefitSettings CreateDefaultSettings()
	{
		JsonSerializerOptions options = SystemTextJsonContentSerializer.GetDefaultJsonSerializerOptions();
		options.NumberHandling = JsonNumberHandling.AllowReadingFromString;
		options.Converters.Add(new ServiceNowObjectConverter());
		options.Converters.Add(new JsonStringEnumConverter<ServiceNowEnums.DisplayValuePreference>(JsonNamingPolicy.CamelCase));
		return RefitSettings.ForJsonContext(new ServiceNowJsonSerializerContext(options));
	}
}
