// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Gmail (Google Workspace)-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusGmailServiceCollectionExtensions
{
	/// <summary>
	/// The key the <see cref="GmailService"/> of a registration is stored under. The type is internal, so the client does not become a public service of the
	/// consumer's container.
	/// </summary>
	/// <param name="ServiceKey">The service key of the registration, or <see langword="null"/> for the unkeyed one.</param>
	internal sealed record ClientKey(string? ServiceKey);

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Gmail integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusEmailNotificationService"/> backed by the Gmail API.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusEmailNotificationService"/>
	/// is registered as a keyed singleton accessible by this key, and <see cref="OpsRotaPlusGmailOptions"/> is resolved
	/// by that same key from <see cref="IOptionsMonitor{TOptions}"/> - letting Gmail coexist with other email
	/// providers registered behind the same interface (e.g. SMTP, Outlook).
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusGmailOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusGmail(&quot;OpsRotaPlusGmail&quot;);
	/// // IOpsRotaPlusEmailNotificationService will be available for DI using the specified Gmail service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusEmailNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusGmail(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusGmailOptions>, OpsRotaPlusGmailOptionsValidator>());
		_ = serviceDescriptors.AddOptions<OpsRotaPlusGmailOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();

		// The container owns the client, because the factory below creates it: it is disposed with the container.
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		ClientKey clientKey = new(string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey);
		serviceDescriptors.TryAddKeyedSingleton<GmailService>(clientKey, (sp, _) =>
			CreateGmailService(sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusGmailOptions>>().Get(optionsName)));

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusEmailNotificationService>(serviceKey, (sp, _) =>
			{
				IOptionsMonitor<OpsRotaPlusGmailOptions> gmailOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusGmailOptions>>();
				OpsRotaPlusGmailOptions gmailOptions = gmailOptionsMonitor.Get(serviceKey);
				GmailService gmailService = sp.GetRequiredKeyedService<GmailService>(clientKey);
				ILogger<OpsRotaPlusEmailNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusEmailNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusEmailNotificationService(gmailService, gmailOptions, logger, redactorProvider);
			});
		}
		else
		{
			serviceDescriptors.TryAddSingleton<IOpsRotaPlusEmailNotificationService>(sp =>
			{
				IOptionsMonitor<OpsRotaPlusGmailOptions> gmailOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusGmailOptions>>();
				OpsRotaPlusGmailOptions gmailOptions = gmailOptionsMonitor.CurrentValue;
				GmailService gmailService = sp.GetRequiredKeyedService<GmailService>(clientKey);
				ILogger<OpsRotaPlusEmailNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusEmailNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusEmailNotificationService(gmailService, gmailOptions, logger, redactorProvider);
			});
		}

		return serviceDescriptors;
	}

	/// <summary>
	/// Builds a <see cref="GmailService"/> authenticated as <see cref="OpsRotaPlusGmailOptions.SenderEmail"/> via
	/// domain-wide delegation (<see cref="ServiceAccountCredential.Initializer.User"/>), scoped to <see cref="GmailService.Scope.GmailSend"/>.
	/// </summary>
	/// <param name="gmailOptions">The validated Gmail configuration options to authenticate with.</param>
	/// <returns>A <see cref="GmailService"/> ready to call the Gmail API as the impersonated Workspace user.</returns>
	private static GmailService CreateGmailService(OpsRotaPlusGmailOptions gmailOptions)
	{
		ServiceAccountCredential.Initializer initializer = new(gmailOptions.ServiceAccountEmail)
		{
			Scopes = [GmailService.Scope.GmailSend],
			User = gmailOptions.SenderEmail,
		};

		ServiceAccountCredential credential = new(initializer.FromPrivateKey(gmailOptions.PrivateKey));

		return new GmailService(new BaseClientService.Initializer
		{
			HttpClientInitializer = credential,
			ApplicationName = "OpsRotaPlus",
		});
	}
}
