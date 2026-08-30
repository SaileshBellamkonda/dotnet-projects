// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Twilio-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusTwilioServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Twilio integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPhoneCallNotificationService"/> and
	/// <see cref="IOpsRotaPlusSmsNotificationService"/> using a keyed Twilio service.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// and <see cref="IOpsRotaPlusSmsNotificationService"/> are registered as keyed singletons accessible by this key.
	/// </param>
	/// <param name="twilioServiceKey">
	/// Optional service key for resolving a keyed <see cref="ITwilioRestClient"/> from the DI container.
	/// If <see langword="null"/> or whitespace, the default <see cref="ITwilioRestClient"/> is resolved from DI.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// This method registers <see cref="IOpsRotaPlusPhoneCallNotificationService"/> and <see cref="IOpsRotaPlusSmsNotificationService"/>
	/// as singletons, resolving dependencies from the DI container using the provided service key.
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusTwilioOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusTwilio(&quot;OpsRotaPlusTwilio&quot;);
	/// // IOpsRotaPlusPhoneCallNotificationService and IOpsRotaPlusSmsNotificationService will be available for DI using the specified Twilio service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusTwilio(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null,
		string? twilioServiceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusTwilioOptions>, OpsRotaPlusTwilioOptionsValidator>());
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		_ = serviceDescriptors.AddOptions<OpsRotaPlusTwilioOptions>(optionsName).ValidateOnStart();

		TryAddService<IOpsRotaPlusPhoneCallNotificationService>(serviceDescriptors, serviceKey, optionsName, (sp, twilioOptions) => new OpsRotaPlusPhoneCallNotificationService(
			string.IsNullOrWhiteSpace(twilioServiceKey)
				? sp.GetRequiredService<ITwilioRestClient>()
				: sp.GetRequiredKeyedService<ITwilioRestClient>(twilioServiceKey),
			twilioOptions,
			sp.GetService<ILogger<OpsRotaPlusPhoneCallNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		TryAddService<IOpsRotaPlusSmsNotificationService>(serviceDescriptors, serviceKey, optionsName, (sp, twilioOptions) => new OpsRotaPlusSmsNotificationService(
			string.IsNullOrWhiteSpace(twilioServiceKey)
				? sp.GetRequiredService<ITwilioRestClient>()
				: sp.GetRequiredKeyedService<ITwilioRestClient>(twilioServiceKey),
			twilioOptions,
			sp.GetService<ILogger<OpsRotaPlusSmsNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		return serviceDescriptors;
	}

	/// <summary>
	/// Registers <typeparamref name="TService"/> as a singleton, keyed when <paramref name="serviceKey"/> is given, so the keyed and the unkeyed
	/// registration are built the same way.
	/// </summary>
	/// <typeparam name="TService">The notification service contract.</typeparam>
	/// <param name="services">The collection to register on.</param>
	/// <param name="serviceKey">The service key, or <see langword="null"/> or white space for an unkeyed registration.</param>
	/// <param name="optionsName">The name of the options the service reads.</param>
	/// <param name="factory">Creates the service from the provider and those options.</param>
	private static void TryAddService<TService>(
		IServiceCollection services,
		string? serviceKey,
		string optionsName,
		Func<IServiceProvider, OpsRotaPlusTwilioOptions, TService> factory)
		where TService : class
	{
		Func<IServiceProvider, TService> create = sp => factory(sp, sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusTwilioOptions>>().Get(optionsName));

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			services.TryAddKeyedSingleton<TService>(serviceKey, (sp, _) => create(sp));
		}
		else
		{
			services.TryAddSingleton(create);
		}
	}
}
