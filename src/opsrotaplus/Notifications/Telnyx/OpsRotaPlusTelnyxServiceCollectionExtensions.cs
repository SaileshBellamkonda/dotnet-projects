// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Telnyx-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusTelnyxServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Telnyx integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPhoneCallNotificationService"/>,
	/// <see cref="IOpsRotaPlusSmsNotificationService"/> and <see cref="IOpsRotaPlusSmsStatusService"/> backed by the Telnyx API.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// and <see cref="IOpsRotaPlusSmsNotificationService"/> are registered as keyed singletons accessible by this key, and
	/// <see cref="OpsRotaPlusTelnyxOptions"/> is resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/> -
	/// letting multiple Telnyx accounts (or multiple SMS/voice vendors entirely, see <c>OpsRotaPlus.Notifications.Twilio</c>/
	/// <c>OpsRotaPlus.Notifications.Plivo</c>) coexist behind the same domain interfaces.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// Like Plivo, the Telnyx .NET SDK exposes no client interface to resolve from DI - <see cref="MessageService"/>
	/// and <see cref="CallControlDialService"/> are concrete classes constructed directly from
	/// <see cref="OpsRotaPlusTelnyxOptions"/>' API key, once per registration.
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusTelnyxOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusTelnyx(&quot;OpsRotaPlusTelnyx&quot;);
	/// // IOpsRotaPlusPhoneCallNotificationService and IOpsRotaPlusSmsNotificationService will be available for DI using the specified Telnyx service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusTelnyx(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusTelnyxOptions>, OpsRotaPlusTelnyxOptionsValidator>());
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		_ = serviceDescriptors.AddOptions<OpsRotaPlusTelnyxOptions>(optionsName).ValidateOnStart();

		TryAddService<IOpsRotaPlusPhoneCallNotificationService>(serviceDescriptors, serviceKey, optionsName, static (sp, telnyxOptions) => new OpsRotaPlusPhoneCallNotificationService(
			new CallControlDialService(telnyxOptions.ApiKey),
			telnyxOptions,
			sp.GetService<ILogger<OpsRotaPlusPhoneCallNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		// The one service class sends and looks up the status, so both contracts are built the same way.
		Func<IServiceProvider, OpsRotaPlusTelnyxOptions, OpsRotaPlusSmsNotificationService> createSmsService = static (sp, telnyxOptions) => new OpsRotaPlusSmsNotificationService(
			new MessageService(telnyxOptions.ApiKey),
			telnyxOptions,
			sp.GetService<ILogger<OpsRotaPlusSmsNotificationService>>(),
			sp.GetService<IRedactorProvider>());
		// The status service goes in only together with the send service of this vendor: when another vendor's send service already holds the key,
		// a status lookup of this vendor would be asked about message ids that it never sent.
		bool sendServiceTaken = serviceDescriptors.Any(descriptor => descriptor.ServiceType == typeof(IOpsRotaPlusSmsNotificationService)
			&& Equals(descriptor.ServiceKey, string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey));
		TryAddService<IOpsRotaPlusSmsNotificationService>(serviceDescriptors, serviceKey, optionsName, createSmsService);
		if (!sendServiceTaken)
		{
			TryAddService<IOpsRotaPlusSmsStatusService>(serviceDescriptors, serviceKey, optionsName, createSmsService);
		}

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
		Func<IServiceProvider, OpsRotaPlusTelnyxOptions, TService> factory)
		where TService : class
	{
		Func<IServiceProvider, TService> create = sp => factory(sp, sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusTelnyxOptions>>().Get(optionsName));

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
