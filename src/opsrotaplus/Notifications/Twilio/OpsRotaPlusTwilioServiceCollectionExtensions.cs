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
	/// The key the <see cref="ITwilioRestClient"/> of a registration is stored under. The type is internal, so the client does not become a public service of the
	/// consumer's container.
	/// </summary>
	/// <param name="ServiceKey">The service key of the registration, or <see langword="null"/> for the unkeyed one.</param>
	internal sealed record ClientKey(string? ServiceKey);

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Twilio integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPhoneCallNotificationService"/>,
	/// <see cref="IOpsRotaPlusSmsNotificationService"/> and <see cref="IOpsRotaPlusSmsStatusService"/> backed by the Twilio API.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// and <see cref="IOpsRotaPlusSmsNotificationService"/> are registered as keyed singletons accessible by this key.
	/// </param>
	/// <param name="twilioServiceKey">
	/// Optional key of an <see cref="ITwilioRestClient"/> of your own in the DI container.
	/// If <see langword="null"/> or whitespace, the client is built from <see cref="OpsRotaPlusTwilioOptions.AccountSid"/> and
	/// <see cref="OpsRotaPlusTwilioOptions.AuthToken"/>, which are then required.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// This method registers <see cref="IOpsRotaPlusPhoneCallNotificationService"/> and <see cref="IOpsRotaPlusSmsNotificationService"/>
	/// as singletons that share one <see cref="ITwilioRestClient"/>.
	/// <para>
	/// The options are validated when they are read and, in a host, when it starts, so a missing setting fails there instead of surfacing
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
		OptionsBuilder<OpsRotaPlusTwilioOptions> options = serviceDescriptors.AddOptions<OpsRotaPlusTwilioOptions>(optionsName).ValidateOnStart();

		// One client for each registration, shared by the SMS and the phone call service. The first call decides where it comes from.
		ClientKey clientKey = new(string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey);
		if (!serviceDescriptors.Any(descriptor => clientKey.Equals(descriptor.ServiceKey)))
		{
			if (string.IsNullOrWhiteSpace(twilioServiceKey))
			{
				_ = options
					.Validate(static twilio => !string.IsNullOrWhiteSpace(twilio.AccountSid), "AccountSid is required when no twilioServiceKey is given.")
					.Validate(static twilio => !string.IsNullOrWhiteSpace(twilio.AuthToken), "AuthToken is required when no twilioServiceKey is given.");
				serviceDescriptors.AddKeyedSingleton<ITwilioRestClient>(clientKey, (sp, _) =>
				{
					OpsRotaPlusTwilioOptions twilio = sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusTwilioOptions>>().Get(optionsName);
					return new TwilioRestClient(twilio.AccountSid, twilio.AuthToken);
				});
			}
			else
			{
				serviceDescriptors.AddKeyedSingleton(clientKey, (sp, _) => sp.GetRequiredKeyedService<ITwilioRestClient>(twilioServiceKey));
			}
		}

		TryAddService<IOpsRotaPlusPhoneCallNotificationService>(serviceDescriptors, serviceKey, optionsName, (sp, twilioOptions) => new OpsRotaPlusPhoneCallNotificationService(
			sp.GetRequiredKeyedService<ITwilioRestClient>(clientKey),
			twilioOptions,
			sp.GetService<ILogger<OpsRotaPlusPhoneCallNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		// The one service class sends and looks up the status, so both contracts are built the same way.
		Func<IServiceProvider, OpsRotaPlusTwilioOptions, OpsRotaPlusSmsNotificationService> createSmsService = (sp, twilioOptions) => new OpsRotaPlusSmsNotificationService(
			sp.GetRequiredKeyedService<ITwilioRestClient>(clientKey),
			twilioOptions,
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
