// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of a generic-webhook-backed service for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusWebhookServiceCollectionExtensions
{
	/// <summary>
	/// The default HTTP client key used when the caller does not request a keyed registration.
	/// </summary>
	private const string DefaultKey = "OpsRotaPlusWebhook";

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus generic webhook notifications.
	/// Enables dependency injection of <see cref="IOpsRotaPlusWebhookNotificationService"/> backed by a plain
	/// HTTP POST to a caller-supplied URL.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusWebhookNotificationService"/>
	/// is registered as a keyed transient service accessible by this key, and its underlying named
	/// <see cref="HttpClient"/> is created under that same key.
	/// </param>
	/// <param name="configure">
	/// Optional configuration of the <see cref="OpsRotaPlusWebhookOptions"/> of this registration, which are named options under
	/// <paramref name="serviceKey"/> (the default name without one).
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// Registered <see langword="transient"/>, not singleton, matching this repo's <see cref="IHttpClientFactory"/>
	/// guidance for a service that captures an <see cref="HttpClient"/> at construction.
	/// <para>
	/// Registration uses <c>TryAdd</c>: a second call for the same service (and key) is ignored and the first registration wins. As with any
	/// options, though, the <paramref name="configure"/> delegate of every call applies.
	/// </para>
	/// <para>
	/// The named <see cref="HttpClient"/> has no <see cref="IHttpClientFactory"/> loggers: they write the request path, which holds the
	/// secret token of the webhook URL.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddOpsRotaPlusWebhook();
	/// // IOpsRotaPlusWebhookNotificationService will be available for DI.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusWebhookNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusWebhook(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null,
		Action<OpsRotaPlusWebhookOptions>? configure = null)
	{
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		OptionsBuilder<OpsRotaPlusWebhookOptions> optionsBuilder = serviceDescriptors.AddOptions<OpsRotaPlusWebhookOptions>(optionsName);
		if (configure is not null)
		{
			optionsBuilder.Configure(configure);
		}

		string httpClientKey = string.IsNullOrWhiteSpace(serviceKey) ? DefaultKey : serviceKey;

		// The factory's loggers write the request path, and a webhook URL carries its secret token there.
		serviceDescriptors.AddHttpClient(httpClientKey).RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler((handler, sp) =>
		{
			// A followed redirect would leave the allow-list: only the first URL is checked. A list of '*' alone restricts nothing.
			if (sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusWebhookOptions>>().Get(optionsName).AllowedHosts is ["*"])
			{
				return;
			}

			if (handler is SocketsHttpHandler socketsHandler)
			{
				socketsHandler.AllowAutoRedirect = false;
			}
			else if (handler is HttpClientHandler clientHandler)
			{
				clientHandler.AllowAutoRedirect = false;
			}
		});

		// Transient on purpose, unlike the adapters that hold a vendor client for the life of the process: the service captures an HttpClient from
		// IHttpClientFactory, and a singleton would keep its handler past the factory's handler lifetime.
		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedTransient<IOpsRotaPlusWebhookNotificationService>(serviceKey, (sp, _) =>
			{
				IHttpClientFactory httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
				HttpClient httpClient = httpClientFactory.CreateClient(httpClientKey);
				ILogger<OpsRotaPlusWebhookNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusWebhookNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				OpsRotaPlusWebhookOptions options = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusWebhookOptions>>().Get(optionsName);
				return new OpsRotaPlusWebhookNotificationService(httpClient, logger, redactorProvider, options);
			});
		}
		else
		{
			serviceDescriptors.TryAddTransient<IOpsRotaPlusWebhookNotificationService>(sp =>
			{
				IHttpClientFactory httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
				HttpClient httpClient = httpClientFactory.CreateClient(httpClientKey);
				ILogger<OpsRotaPlusWebhookNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusWebhookNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				OpsRotaPlusWebhookOptions options = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusWebhookOptions>>().Get(optionsName);
				return new OpsRotaPlusWebhookNotificationService(httpClient, logger, redactorProvider, options);
			});
		}

		return serviceDescriptors;
	}
}
