// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Azure Notification Hubs-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusAzureNotificationHubsServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Azure Notification Hubs integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPushNotificationService"/> backed by an
	/// <see cref="INotificationHubClient"/>.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPushNotificationService"/>
	/// is registered as a keyed singleton accessible by this key, and <see cref="OpsRotaPlusAzureNotificationHubsOptions"/>
	/// is resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/> - letting multiple notification hubs
	/// coexist behind the same interface.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusAzureNotificationHubsOptions"/> (for example <c>[Required]</c>) are enforced
	/// when the options are read and, in a host, when it starts, so a missing setting fails there instead of surfacing
	/// as a null credential at the first send.
	/// </para>
	/// <para>
	/// The options are read once, when the singleton service is first created, so a configuration reload is not applied
	/// to it afterwards. Registration uses <c>TryAdd</c>: a second call for the same service (and key) is ignored and the
	/// first registration wins.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddOpsRotaPlusAzureNotificationHubs(&quot;OpsRotaPlusPush&quot;);
	/// // IOpsRotaPlusPushNotificationService will be available for DI using the specified notification hub.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusPushNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusAzureNotificationHubs(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusAzureNotificationHubsOptions>, OpsRotaPlusAzureNotificationHubsOptionsValidator>());
		_ = serviceDescriptors.AddOptions<OpsRotaPlusAzureNotificationHubsOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusPushNotificationService>(serviceKey, (sp, _) =>
			{
				IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions> hubOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions>>();
				OpsRotaPlusAzureNotificationHubsOptions hubOptions = hubOptionsMonitor.Get(serviceKey);
				INotificationHubClient notificationHubClient = NotificationHubClient.CreateClientFromConnectionString(hubOptions.ConnectionString, hubOptions.HubName);
				ILogger<OpsRotaPlusPushNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusPushNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusPushNotificationService(notificationHubClient, logger, redactorProvider);
			});
		}
		else
		{
			serviceDescriptors.TryAddSingleton<IOpsRotaPlusPushNotificationService>(sp =>
			{
				IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions> hubOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusAzureNotificationHubsOptions>>();
				OpsRotaPlusAzureNotificationHubsOptions hubOptions = hubOptionsMonitor.CurrentValue;
				INotificationHubClient notificationHubClient = NotificationHubClient.CreateClientFromConnectionString(hubOptions.ConnectionString, hubOptions.HubName);
				ILogger<OpsRotaPlusPushNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusPushNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusPushNotificationService(notificationHubClient, logger, redactorProvider);
			});
		}

		return serviceDescriptors;
	}
}
