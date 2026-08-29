// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of SMTP-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusSmtpServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus SMTP integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusEmailNotificationService"/> backed by <see cref="SmtpClient"/>.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusEmailNotificationService"/>
	/// is registered as a keyed singleton accessible by this key, and <see cref="OpsRotaPlusSmtpOptions"/> is resolved by
	/// that same key from <see cref="IOptionsMonitor{TOptions}"/> - letting SMTP coexist with other email providers
	/// registered behind the same interface (e.g. Outlook, Gmail).
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusSmtpOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusSmtp(&quot;OpsRotaPlusSmtp&quot;);
	/// // IOpsRotaPlusEmailNotificationService will be available for DI using the specified SMTP service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusEmailNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusSmtp(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusSmtpOptions>, OpsRotaPlusSmtpOptionsValidator>());
		_ = serviceDescriptors.AddOptions<OpsRotaPlusSmtpOptions>(string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey).ValidateOnStart();

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			serviceDescriptors.TryAddKeyedSingleton<IOpsRotaPlusEmailNotificationService>(serviceKey, (sp, _) =>
			{
				IOptionsMonitor<OpsRotaPlusSmtpOptions> smtpOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusSmtpOptions>>();
				OpsRotaPlusSmtpOptions smtpOptions = smtpOptionsMonitor.Get(serviceKey);
				ILogger<OpsRotaPlusEmailNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusEmailNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusEmailNotificationService(smtpOptions, logger, redactorProvider);
			});
		}
		else
		{
			serviceDescriptors.TryAddSingleton<IOpsRotaPlusEmailNotificationService>(sp =>
			{
				IOptionsMonitor<OpsRotaPlusSmtpOptions> smtpOptionsMonitor = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusSmtpOptions>>();
				OpsRotaPlusSmtpOptions smtpOptions = smtpOptionsMonitor.CurrentValue;
				ILogger<OpsRotaPlusEmailNotificationService>? logger = sp.GetService<ILogger<OpsRotaPlusEmailNotificationService>>();
				IRedactorProvider? redactorProvider = sp.GetService<IRedactorProvider>();
				return new OpsRotaPlusEmailNotificationService(smtpOptions, logger, redactorProvider);
			});
		}

		return serviceDescriptors;
	}
}
