// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Slack-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusSlackServiceCollectionExtensions
{
	/// <summary>
	/// The default service/HTTP client key used when the caller does not request a keyed registration.
	/// </summary>
	private const string DefaultKey = "OpsRotaPlusSlack";

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Slack integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusSlackNotificationService"/> backed by Slack's Web API.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusSlackNotificationService"/>
	/// is registered as a keyed transient service accessible by this key, and <see cref="OpsRotaPlusSlackOptions"/> is
	/// resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/> - letting multiple Slack workspaces
	/// coexist behind the same interface.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Registered <see langword="transient"/>, not singleton like the other OpsRotaPlus notification channels: the
	/// underlying <see cref="IJsonHttpClient"/> this service depends on is itself keyed-transient (<see cref="HttpServiceCollectionExtensions.AddJsonHttpClient"/>),
	/// so a singleton registration here would capture it for the app's lifetime - a captive-dependency anti-pattern
	/// that defeats <see cref="IHttpClientFactory"/>'s handler-rotation behavior.
	/// </para>
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusSlackOptions"/> (for example <c>[Required]</c>) are enforced
	/// when the options are read and, in a host, when it starts, so a missing setting fails there instead of surfacing
	/// as a null credential at the first send. Options are read each time an instance of the service is resolved (the
	/// service is transient), so a configuration reload reaches instances resolved after it, not instances already held.
	/// </para>
	/// <para>
	/// Registration uses <c>TryAdd</c>: a second call for the same service (and key) is ignored and the first registration wins.
	/// </para>
	/// <para>
	/// The named <see cref="HttpClient"/> has no <see cref="IHttpClientFactory"/> loggers: at the trace level their entries carry the request
	/// headers, and with them the bot token.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddOpsRotaPlusSlack(&quot;OpsRotaPlusSlack&quot;);
	/// // IOpsRotaPlusSlackNotificationService will be available for DI using the specified Slack workspace.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusSlackNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusSlack(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusSlackOptions>, OpsRotaPlusSlackOptionsValidator>());
		_ = serviceDescriptors.AddOptions<OpsRotaPlusSlackOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();

		string httpClientKey = string.IsNullOrWhiteSpace(serviceKey) ? DefaultKey : serviceKey;

		IHttpClientBuilder httpClientBuilder = serviceDescriptors.AddHttpClient(httpClientKey, httpClient => httpClient.BaseAddress = new Uri("https://slack.com"));
		serviceDescriptors.AddJsonHttpClient(httpClientKey, httpClientKey);
		// The factory's loggers keep the request headers, and with them the bot token, in the state of their entries; redaction of a header
		// reaches the message text only. This client writes no factory line at all, so the removal comes last: AddJsonHttpClient adds the
		// safe logger, and the last registration wins.
		_ = httpClientBuilder.RemoveAllLoggers();

		// Transient on purpose, unlike the adapters that hold a vendor client for the life of the process: the service captures an HttpClient from
		// IHttpClientFactory, and a singleton would keep its handler past the factory's handler lifetime.
		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedTransient<IOpsRotaPlusSlackNotificationService>(serviceKey, (sp, _) =>
			{
				IJsonHttpClient jsonHttpClient = sp.GetRequiredKeyedService<IJsonHttpClient>(httpClientKey);
				IOptionsMonitor<OpsRotaPlusSlackOptions> slackOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusSlackOptions>>();
				OpsRotaPlusSlackOptions slackOptions = slackOptionsMonitor.Get(serviceKey);
				ILogger<OpsRotaPlusSlackNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusSlackNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusSlackNotificationService(jsonHttpClient, slackOptions, logger, redactorProvider);
			});
		}
		else
		{
			serviceDescriptors.TryAddTransient<IOpsRotaPlusSlackNotificationService>(sp =>
			{
				IJsonHttpClient jsonHttpClient = sp.GetRequiredKeyedService<IJsonHttpClient>(httpClientKey);
				IOptionsMonitor<OpsRotaPlusSlackOptions> slackOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusSlackOptions>>();
				OpsRotaPlusSlackOptions slackOptions = slackOptionsMonitor.CurrentValue;
				ILogger<OpsRotaPlusSlackNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusSlackNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusSlackNotificationService(jsonHttpClient, slackOptions, logger, redactorProvider);
			});
		}

		return serviceDescriptors;
	}
}
