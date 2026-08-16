// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Registers the HTTP-backed <see cref="IWorkflowStore"/> implementation in the dependency injection container.
/// </summary>
/// <remarks>
/// <strong>Not built on <c>IHttpClientFactory</c>'s typed-client registration, deliberately.</strong>
/// <c>AddRefitClient&lt;T&gt;()</c> keys its named <see cref="HttpClient"/> by the interface type alone, so a second
/// call for a second hub would silently reconfigure the first hub's client rather than adding an independent one —
/// exactly the keyed-multi-hub shape <c>AddPostgreSqlWorkflowStore</c> supports via <c>serviceKey</c>. Each
/// registration therefore builds its own <see cref="HttpClient"/> directly and
/// wraps it with <see cref="RestService.ForGenerated{T}(HttpClient, RefitSettings)"/>, mirroring how
/// <c>AddPostgreSqlWorkflowStore</c> constructs its store from a factory delegate rather than relying on generic DI
/// resolution. A single long-lived <see cref="HttpClient"/> per registration is the classic safe pattern here
/// anyway — the socket-exhaustion problem <c>IHttpClientFactory</c> solves is about short-lived clients, and this
/// one lives exactly as long as the <see cref="IWorkflowStore"/> singleton holding it. Because it lives that long, its
/// handler recycles pooled connections (<see cref="SocketsHttpHandler.PooledConnectionLifetime"/>), so the client follows DNS changes of the remote API.
/// </remarks>
/// <example>
/// <para><b>Non-Keyed Registration:</b></para>
/// <code>
/// builder.Services.AddHttpWorkflowStore(options =>
/// {
///     options.BaseAddress = new Uri("https://workflow-api.internal");
///     options.HubName = "default";
///     options.ApiKey = apiKey;
/// });
/// </code>
/// <para><b>Keyed Registration (Multiple Hubs):</b></para>
/// <code>
/// builder.Services.AddHttpWorkflowStore(
///     options => { options.BaseAddress = new Uri("https://workflow-api.internal"); options.HubName = "tenant1-hub"; options.ApiKey = tenant1Key; },
///     serviceKey: "tenant1");
/// </code>
/// </example>
/// <seealso cref="IServiceCollection"/>
/// <seealso cref="IWorkflowStore"/>
public static class WorkflowStoreHttpServiceCollectionExtensions
{
	/// <summary>
	/// Registers the HTTP-backed <see cref="IWorkflowStore"/> implementation in the dependency injection container.
	/// </summary>
	/// <param name="services">The <see cref="IServiceCollection"/> to add services to.</param>
	/// <param name="configureOptions">Configures the store's options — see <see cref="HttpWorkflowStoreOptions"/>.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed registration, enabling more than one task hub's store in the same process.
	/// If <see langword="null"/> or whitespace, the store is registered as a standard (non-keyed) singleton.
	/// </param>
	/// <param name="configureClient">
	/// An optional hook to further configure the underlying <see cref="HttpClient"/> — e.g. to attach a bearer
	/// token so <see cref="IWorkflowStoreLifecycle.CreateIfNotExistsAsync"/>/<see cref="IWorkflowStoreLifecycle.DeleteAsync"/>
	/// can reach the JWT-only admin plane. Runs after <see cref="HttpWorkflowStoreOptions.ApiKey"/> is attached, so
	/// it may add headers but should not remove the <c>X-API-Key</c> one.
	/// </param>
	/// <returns>The <see cref="IServiceCollection"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="configureOptions"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">When the store is resolved: <see cref="HttpWorkflowStoreOptions.BaseAddress"/> is not an absolute URI, <see cref="HttpWorkflowStoreOptions.ApiKey"/> is blank, or <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> is not strictly positive.</exception>
	public static IServiceCollection AddHttpWorkflowStore(
		this IServiceCollection services,
		Action<HttpWorkflowStoreOptions> configureOptions,
		string? serviceKey = null,
		Action<HttpClient>? configureClient = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		if (string.IsNullOrWhiteSpace(serviceKey))
		{
			services.Configure(configureOptions);
			services.TryAddSingleton(sp => CreateStore(sp.GetRequiredService<IOptions<HttpWorkflowStoreOptions>>().Value, configureClient, sp.GetService<IMeterFactory>()));
			services.TryAddSingleton<IWorkflowStore>(sp => sp.GetRequiredService<HttpWorkflowStore>());
		}
		else
		{
			services.Configure(serviceKey, configureOptions);
			services.TryAddKeyedSingleton(serviceKey, (sp, key) => CreateStore(sp.GetRequiredService<IOptionsMonitor<HttpWorkflowStoreOptions>>().Get((string)key!), configureClient, sp.GetService<IMeterFactory>()));
			services.TryAddKeyedSingleton<IWorkflowStore>(serviceKey, (sp, key) => sp.GetRequiredKeyedService<HttpWorkflowStore>(key));
		}

		return services;
	}

	/// <summary>How long a pooled connection of the store's <see cref="HttpClient"/> is reused before it is replaced.</summary>
	internal static readonly TimeSpan HandlerPooledConnectionLifetime = TimeSpan.FromMinutes(2);

	/// <summary>Creates the message handler of the store's <see cref="HttpClient"/>.</summary>
	/// <returns>The handler; the <see cref="HttpClient"/> that wraps it disposes it.</returns>
	/// <remarks>
	/// A long-lived store keeps its client for the life of the process, and a connection that is never closed never
	/// sees a DNS change of the remote API, so the pooled connections are recycled after
	/// <see cref="HandlerPooledConnectionLifetime"/>.
	/// </remarks>
	internal static HttpMessageHandler CreateHandler() => new SocketsHttpHandler { PooledConnectionLifetime = HandlerPooledConnectionLifetime };

	/// <summary>
	/// Builds an <see cref="HttpWorkflowStore"/> from validated options: a dedicated <see cref="HttpClient"/>
	/// carrying the configured <c>X-API-Key</c> header, wrapped as <see cref="IWorkflowStoreApiClient"/>.
	/// </summary>
	/// <param name="options">The resolved options.</param>
	/// <param name="configureClient">The optional client-configuration hook.</param>
	/// <param name="meterFactory">Optional factory for creating this instance's telemetry meter — see <c>StoreMetrics</c>.</param>
	/// <returns>The constructed store.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of httpClient transfers to the returned HttpWorkflowStore, which implements IDisposable specifically to own and dispose it - see that type's own remarks.")]
	private static HttpWorkflowStore CreateStore(HttpWorkflowStoreOptions options, Action<HttpClient>? configureClient, IMeterFactory? meterFactory)
	{
		if (options.BaseAddress is not { IsAbsoluteUri: true })
		{
			throw new InvalidOperationException(
				$"{nameof(HttpWorkflowStoreOptions)}.{nameof(HttpWorkflowStoreOptions.BaseAddress)} must be an absolute URI.");
		}

		if (string.IsNullOrWhiteSpace(options.ApiKey))
		{
			throw new InvalidOperationException(
				$"{nameof(HttpWorkflowStoreOptions)}.{nameof(HttpWorkflowStoreOptions.ApiKey)} must not be empty.");
		}

		if (options.HttpClientTimeout <= TimeSpan.Zero)
		{
			throw new InvalidOperationException(
				$"{nameof(HttpWorkflowStoreOptions)}.{nameof(HttpWorkflowStoreOptions.HttpClientTimeout)} must be strictly positive.");
		}

		if (string.IsNullOrWhiteSpace(options.HubName))
		{
			throw new InvalidOperationException(
				$"{nameof(HttpWorkflowStoreOptions)}.{nameof(HttpWorkflowStoreOptions.HubName)} must not be empty.");
		}

		HttpClient httpClient = new(CreateHandler())
		{
			BaseAddress = options.BaseAddress,
			Timeout = options.HttpClientTimeout,
		};
		httpClient.DefaultRequestHeaders.Add("X-API-Key", options.ApiKey);
		configureClient?.Invoke(httpClient);

		RefitSettings settings = new()
		{
			ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
			{
				// Refit builds no type metadata by itself
				TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
				PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
				DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
				PropertyNameCaseInsensitive = true,
				Converters = { new JsonStringEnumConverter() },
			}),
		};

		IWorkflowStoreApiClient apiClient = RestService.ForGenerated<IWorkflowStoreApiClient>(httpClient, settings);
		return new HttpWorkflowStore(apiClient, httpClient, options.HubName, options.HttpClientTimeout, meterFactory);
	}
}
