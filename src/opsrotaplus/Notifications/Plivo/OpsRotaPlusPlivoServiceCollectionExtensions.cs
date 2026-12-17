// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Plivo-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusPlivoServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Plivo integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPhoneCallNotificationService"/>,
	/// <see cref="IOpsRotaPlusSmsNotificationService"/> and <see cref="IOpsRotaPlusSmsStatusService"/> backed by a Plivo REST client.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// and <see cref="IOpsRotaPlusSmsNotificationService"/> are registered as keyed singletons accessible by this key, and
	/// <see cref="OpsRotaPlusPlivoOptions"/> is resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/> - letting
	/// multiple Plivo accounts (or multiple SMS/voice vendors entirely, see <c>OpsRotaPlus.Notifications.Twilio</c>) coexist behind
	/// the same domain interfaces.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Unlike <c>OpsRotaPlus.Notifications.Twilio</c>, the Plivo .NET SDK exposes no client interface to resolve from DI - its
	/// <c>PlivoApi</c> client is a concrete class constructed directly from <see cref="OpsRotaPlusPlivoOptions"/>'
	/// credentials, once per registration, rather than resolved as a separate keyed/non-keyed service.
	/// </para>
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusPlivoOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusPlivo(&quot;OpsRotaPlusPlivo&quot;);
	/// // IOpsRotaPlusPhoneCallNotificationService and IOpsRotaPlusSmsNotificationService will be available for DI using the specified Plivo service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusPlivo(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusPlivoOptions>, OpsRotaPlusPlivoOptionsValidator>());
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		_ = serviceDescriptors.AddOptions<OpsRotaPlusPlivoOptions>(optionsName).ValidateOnStart();

		TryAddService<IOpsRotaPlusPhoneCallNotificationService>(serviceDescriptors, serviceKey, optionsName, static (sp, plivoOptions) => new OpsRotaPlusPhoneCallNotificationService(
			new PlivoApi(plivoOptions.AuthId, plivoOptions.AuthToken),
			plivoOptions,
			sp.GetService<ILogger<OpsRotaPlusPhoneCallNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		// The one service class sends and looks up the status, so both contracts are built the same way.
		Func<IServiceProvider, OpsRotaPlusPlivoOptions, OpsRotaPlusSmsNotificationService> createSmsService = static (sp, plivoOptions) => new OpsRotaPlusSmsNotificationService(
			new PlivoApi(plivoOptions.AuthId, plivoOptions.AuthToken),
			plivoOptions,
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
		Func<IServiceProvider, OpsRotaPlusPlivoOptions, TService> factory)
		where TService : class
	{
		Func<IServiceProvider, TService> create = sp => factory(sp, sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusPlivoOptions>>().Get(optionsName));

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
