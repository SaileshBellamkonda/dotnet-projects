// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Microsoft Teams-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusTeamsServiceCollectionExtensions
{
	/// <summary>
	/// The default HTTP client key used when the caller does not request a keyed registration.
	/// </summary>
	private const string DefaultKey = "OpsRotaPlusTeams";

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Microsoft Teams integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusTeamsNotificationService"/> backed by a Teams
	/// Workflows webhook.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusTeamsNotificationService"/>
	/// is registered as a keyed transient service accessible by this key, and <see cref="OpsRotaPlusTeamsOptions"/> is
	/// resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/>.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// Registered <see langword="transient"/>, not singleton, matching this repo's <see cref="IHttpClientFactory"/>
	/// guidance for a service that captures an <see cref="HttpClient"/> at construction.
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusTeamsOptions"/> (for example <c>[Required]</c>) are enforced
	/// when the options are read and, in a host, when it starts, so a missing setting fails there instead of surfacing
	/// as a null credential at the first send. Options are read each time an instance of the service is resolved (the
	/// service is transient), so a configuration reload reaches instances resolved after it, not instances already held.
	/// </para>
	/// <para>
	/// Registration uses <c>TryAdd</c>: a second call for the same service (and key) is ignored and the first registration wins.
	/// </para>
	/// <para>
	/// The named <see cref="HttpClient"/> has no <see cref="IHttpClientFactory"/> loggers: they write the request path, which holds the
	/// secret token of the webhook URL.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddOpsRotaPlusTeams(&quot;OpsRotaPlusTeams&quot;);
	/// // IOpsRotaPlusTeamsNotificationService will be available for DI using the specified configuration.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusTeamsNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusTeams(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusTeamsOptions>, OpsRotaPlusTeamsOptionsValidator>());
		_ = serviceDescriptors.AddOptions<OpsRotaPlusTeamsOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();

		string httpClientKey = string.IsNullOrWhiteSpace(serviceKey) ? DefaultKey : serviceKey;

		// The factory's loggers write the request path, and a Teams webhook URL carries its secret token there.
		serviceDescriptors.AddHttpClient(httpClientKey).RemoveAllLoggers();

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedTransient<IOpsRotaPlusTeamsNotificationService>(serviceKey, (sp, _) =>
			{
				IHttpClientFactory httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
				HttpClient httpClient = httpClientFactory.CreateClient(httpClientKey);
				IOptionsMonitor<OpsRotaPlusTeamsOptions> teamsOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusTeamsOptions>>();
				OpsRotaPlusTeamsOptions teamsOptions = teamsOptionsMonitor.Get(serviceKey);
				ILogger<OpsRotaPlusTeamsNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusTeamsNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusTeamsNotificationService(httpClient, teamsOptions, logger, redactorProvider);
			});
		}
		else
		{
			serviceDescriptors.TryAddTransient<IOpsRotaPlusTeamsNotificationService>(sp =>
			{
				IHttpClientFactory httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
				HttpClient httpClient = httpClientFactory.CreateClient(httpClientKey);
				IOptionsMonitor<OpsRotaPlusTeamsOptions> teamsOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusTeamsOptions>>();
				OpsRotaPlusTeamsOptions teamsOptions = teamsOptionsMonitor.CurrentValue;
				ILogger<OpsRotaPlusTeamsNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusTeamsNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusTeamsNotificationService(httpClient, teamsOptions, logger, redactorProvider);
			});
		}

		return serviceDescriptors;
	}
}
