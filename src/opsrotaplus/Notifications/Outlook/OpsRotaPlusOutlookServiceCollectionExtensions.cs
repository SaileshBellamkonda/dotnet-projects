// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Microsoft Outlook (Microsoft Graph)-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusOutlookServiceCollectionExtensions
{
	/// <summary>
	/// The key the <see cref="GraphServiceClient"/> of a registration is stored under. The type is internal, so the client does not become a public service of the
	/// consumer's container.
	/// </summary>
	/// <param name="ServiceKey">The service key of the registration, or <see langword="null"/> for the unkeyed one.</param>
	internal sealed record ClientKey(string? ServiceKey);

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Outlook integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusEmailNotificationService"/> backed by Microsoft Graph.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusEmailNotificationService"/>
	/// is registered as a keyed singleton accessible by this key, and <see cref="OpsRotaPlusOutlookOptions"/> is resolved
	/// by that same key from <see cref="IOptionsMonitor{TOptions}"/> - letting Outlook coexist with other email
	/// providers registered behind the same interface (e.g. SMTP, Gmail).
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusOutlookOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusOutlook(&quot;OpsRotaPlusOutlook&quot;);
	/// // IOpsRotaPlusEmailNotificationService will be available for DI using the specified Outlook service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusEmailNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusOutlook(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusOutlookOptions>, OpsRotaPlusOutlookOptionsValidator>());
		_ = serviceDescriptors.AddOptions<OpsRotaPlusOutlookOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();

		// The container owns the client, because the factory below creates it: it is disposed with the container.
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		ClientKey clientKey = new(string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey);
		serviceDescriptors.TryAddKeyedSingleton<GraphServiceClient>(clientKey, (sp, _) =>
			CreateGraphServiceClient(sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusOutlookOptions>>().Get(optionsName)));

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusEmailNotificationService>(serviceKey, (sp, _) =>
			{
				IOptionsMonitor<OpsRotaPlusOutlookOptions> outlookOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusOutlookOptions>>();
				OpsRotaPlusOutlookOptions outlookOptions = outlookOptionsMonitor.Get(serviceKey);
				GraphServiceClient graphServiceClient = sp.GetRequiredKeyedService<GraphServiceClient>(clientKey);
				ILogger<OpsRotaPlusEmailNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusEmailNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusEmailNotificationService(graphServiceClient, outlookOptions, logger, redactorProvider);
			});
		}
		else
		{
			serviceDescriptors.TryAddSingleton<IOpsRotaPlusEmailNotificationService>(sp =>
			{
				IOptionsMonitor<OpsRotaPlusOutlookOptions> outlookOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusOutlookOptions>>();
				OpsRotaPlusOutlookOptions outlookOptions = outlookOptionsMonitor.CurrentValue;
				GraphServiceClient graphServiceClient = sp.GetRequiredKeyedService<GraphServiceClient>(clientKey);
				ILogger<OpsRotaPlusEmailNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusEmailNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusEmailNotificationService(graphServiceClient, outlookOptions, logger, redactorProvider);
			});
		}

		return serviceDescriptors;
	}

	/// <summary>
	/// Builds a <see cref="GraphServiceClient"/> authenticated app-only via <see cref="ClientSecretCredential"/>,
	/// scoped to <c>https://graph.microsoft.com/.default</c> (the client credentials flow).
	/// </summary>
	/// <param name="outlookOptions">The validated Outlook configuration options to authenticate with.</param>
	/// <returns>A <see cref="GraphServiceClient"/> ready to call Microsoft Graph as the configured app registration.</returns>
	private static GraphServiceClient CreateGraphServiceClient(OpsRotaPlusOutlookOptions outlookOptions)
	{
		ClientSecretCredential credential = new(outlookOptions.TenantId, outlookOptions.ClientId, outlookOptions.ClientSecret);

		return new GraphServiceClient(credential, ["https://graph.microsoft.com/.default"]);
	}
}
