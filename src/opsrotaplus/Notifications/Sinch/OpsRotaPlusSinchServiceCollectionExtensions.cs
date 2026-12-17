// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Sinch-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusSinchServiceCollectionExtensions
{
	/// <summary>
	/// The key the <see cref="ISinchClient"/> of a registration is stored under. The type is internal, so the client does not become a public service of the
	/// consumer's container.
	/// </summary>
	/// <param name="ServiceKey">The service key of the registration, or <see langword="null"/> for the unkeyed one.</param>
	internal sealed record ClientKey(string? ServiceKey);

	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Sinch integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPhoneCallNotificationService"/>,
	/// <see cref="IOpsRotaPlusSmsNotificationService"/> and <see cref="IOpsRotaPlusSmsStatusService"/> backed by the Sinch API.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// and <see cref="IOpsRotaPlusSmsNotificationService"/> are registered as keyed singletons accessible by this key, and
	/// <see cref="OpsRotaPlusSinchOptions"/> is resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/> -
	/// letting multiple Sinch accounts (or multiple SMS/voice vendors entirely, see <c>OpsRotaPlus.Notifications.Twilio</c>/
	/// <c>OpsRotaPlus.Notifications.Plivo</c>/<c>OpsRotaPlus.Notifications.Telnyx</c>/<c>OpsRotaPlus.Notifications.Vonage</c>) coexist behind the
	/// same domain interfaces.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// Unlike Vonage, a single <see cref="ISinchClient"/> serves both SMS and Voice - see
	/// <see cref="OpsRotaPlusSinchOptions"/>'s own remarks for why one client suffices despite the two distinct
	/// credential types.
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusSinchOptions"/> (for example <c>[Required]</c>) are enforced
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
	/// services.AddOpsRotaPlusSinch(&quot;OpsRotaPlusSinch&quot;);
	/// // IOpsRotaPlusPhoneCallNotificationService and IOpsRotaPlusSmsNotificationService will be available for DI using the specified Sinch service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusSinch(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusSinchOptions>, OpsRotaPlusSinchOptionsValidator>());
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		_ = serviceDescriptors.AddOptions<OpsRotaPlusSinchOptions>(optionsName).ValidateOnStart();

		// One client for each registration, shared by the SMS and the phone call service. SinchClient is not disposable.
		ClientKey clientKey = new(string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey);
		serviceDescriptors.TryAddKeyedSingleton<ISinchClient>(clientKey, (sp, _) =>
			CreateSinchClient(sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusSinchOptions>>().Get(optionsName)));

		TryAddService<IOpsRotaPlusPhoneCallNotificationService>(serviceDescriptors, serviceKey, optionsName, (sp, sinchOptions) => new OpsRotaPlusPhoneCallNotificationService(
			sp.GetRequiredKeyedService<ISinchClient>(clientKey),
			sinchOptions,
			sp.GetService<ILogger<OpsRotaPlusPhoneCallNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		// The one service class sends and looks up the status, so both contracts are built the same way.
		Func<IServiceProvider, OpsRotaPlusSinchOptions, OpsRotaPlusSmsNotificationService> createSmsService = (sp, sinchOptions) => new OpsRotaPlusSmsNotificationService(
			sp.GetRequiredKeyedService<ISinchClient>(clientKey),
			sinchOptions,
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
		Func<IServiceProvider, OpsRotaPlusSinchOptions, TService> factory)
		where TService : class
	{
		Func<IServiceProvider, TService> create = sp => factory(sp, sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusSinchOptions>>().Get(optionsName));

		if (!string.IsNullOrWhiteSpace(serviceKey))
		{
			services.TryAddKeyedSingleton<TService>(serviceKey, (sp, _) => create(sp));
		}
		else
		{
			services.TryAddSingleton(create);
		}
	}

	/// <summary>
	/// Builds a <see cref="SinchClient"/> authenticated with the account-level credentials used for SMS; Voice
	/// operations authenticate separately per call via <see cref="ISinchClient.Voice"/>.
	/// </summary>
	/// <param name="sinchOptions">The validated Sinch configuration options to authenticate with.</param>
	/// <returns>A <see cref="SinchClient"/> ready to call the Sinch SMS and Voice APIs.</returns>
	private static SinchClient CreateSinchClient(OpsRotaPlusSinchOptions sinchOptions)
	{
		return new SinchClient(sinchOptions.ProjectId, sinchOptions.KeyId, sinchOptions.KeySecret);
	}
}
