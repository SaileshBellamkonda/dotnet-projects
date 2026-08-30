// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/> to configure OpsRotaPlus infrastructure services.
/// </summary>
/// <remarks>
/// Provides registration of Vonage-backed services for the OpsRotaPlus domain.
/// </remarks>
public static class OpsRotaPlusVonageServiceCollectionExtensions
{
	/// <summary>
	/// Registers infrastructure services required for OpsRotaPlus Vonage integration.
	/// Enables dependency injection of <see cref="IOpsRotaPlusPhoneCallNotificationService"/> and
	/// <see cref="IOpsRotaPlusSmsNotificationService"/> backed by the Vonage API.
	/// </summary>
	/// <param name="serviceDescriptors">The <see cref="IServiceCollection"/> to add the services to. Must not be null.</param>
	/// <param name="serviceKey">
	/// Optional service key for keyed service registration. When provided, <see cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// and <see cref="IOpsRotaPlusSmsNotificationService"/> are registered as keyed singletons accessible by this key, and
	/// <see cref="OpsRotaPlusVonageOptions"/> is resolved by that same key from <see cref="IOptionsMonitor{TOptions}"/> -
	/// letting multiple Vonage accounts (or multiple SMS/voice vendors entirely, see <c>OpsRotaPlus.Notifications.Twilio</c>/
	/// <c>OpsRotaPlus.Notifications.Plivo</c>/<c>OpsRotaPlus.Notifications.Telnyx</c>) coexist behind the same domain interfaces.
	/// </param>
	/// <returns>
	/// The <see cref="IServiceCollection"/> for method chaining after registering OpsRotaPlus infrastructure services.
	/// </returns>
	/// <remarks>
	/// Constructs two separate <see cref="VonageClient"/> instances from the same <see cref="OpsRotaPlusVonageOptions"/> -
	/// see that class's own remarks for why a single shared client cannot serve both SMS (Basic auth) and Voice
	/// (JWT Bearer auth) correctly.
	/// <para>
	/// The options are validated: the data annotations of <see cref="OpsRotaPlusVonageOptions"/> (for example <c>[Required]</c>) are enforced
	/// when the options are read and, in a host, when it starts, so a missing setting fails there instead of surfacing
	/// as a null credential at the first send.
	/// </para>
	/// <para>
	/// The options are read once, when the singleton service is first created, so a configuration reload is not applied
	/// to it afterwards. Registration uses <c>TryAdd</c>: a second call for the same service (and key) is ignored and the
	/// first registration wins.
	/// </para>
	/// <para>
	/// The Vonage SDK has a logger of its own, which is silent until an application calls <c>Vonage.Logger.LogProvider.SetLogFactory</c>.
	/// Once it is set, the SDK writes the recipient number and the message text at <c>Debug</c> level (probed for SMS at least; voice calls are not probed).
	/// This registration wires no SDK logger, so nothing is written unless the application sets one: keep its output out of shared sinks or do not enable <c>Debug</c> in production.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddOpsRotaPlusVonage(&quot;OpsRotaPlusVonage&quot;);
	/// // IOpsRotaPlusPhoneCallNotificationService and IOpsRotaPlusSmsNotificationService will be available for DI using the specified Vonage service.
	/// </code>
	/// </example>
	/// <seealso cref="IOpsRotaPlusPhoneCallNotificationService"/>
	/// <seealso cref="IOpsRotaPlusSmsNotificationService"/>
	/// <seealso cref="IServiceCollection"/>
	/// <seealso href="https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection">Dependency Injection in .NET</seealso>
	public static IServiceCollection AddOpsRotaPlusVonage(
		this IServiceCollection serviceDescriptors,
		string? serviceKey = null)
	{
		// The data annotations of the options (for example [Required]) are enforced when the options are read and, in a host, when it starts.
		serviceDescriptors.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OpsRotaPlusVonageOptions>, OpsRotaPlusVonageOptionsValidator>());
		string optionsName = string.IsNullOrWhiteSpace(serviceKey) ? Options.DefaultName : serviceKey;
		_ = serviceDescriptors.AddOptions<OpsRotaPlusVonageOptions>(optionsName).ValidateOnStart();

		TryAddService<IOpsRotaPlusPhoneCallNotificationService>(serviceDescriptors, serviceKey, optionsName, static (sp, vonageOptions) => new OpsRotaPlusPhoneCallNotificationService(
			CreateVoiceVonageClient(vonageOptions),
			vonageOptions,
			sp.GetService<ILogger<OpsRotaPlusPhoneCallNotificationService>>(),
			sp.GetService<IRedactorProvider>()));

		TryAddService<IOpsRotaPlusSmsNotificationService>(serviceDescriptors, serviceKey, optionsName, static (sp, vonageOptions) => new OpsRotaPlusSmsNotificationService(
			CreateSmsVonageClient(vonageOptions),
			vonageOptions,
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
		Func<IServiceProvider, OpsRotaPlusVonageOptions, TService> factory)
		where TService : class
	{
		Func<IServiceProvider, TService> create = sp => factory(sp, sp.GetRequiredService<IOptionsMonitor<OpsRotaPlusVonageOptions>>().Get(optionsName));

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
	/// Builds a <see cref="VonageClient"/> authenticated via Basic auth, for SMS operations only.
	/// </summary>
	/// <param name="vonageOptions">The validated Vonage configuration options to authenticate with.</param>
	/// <returns>A <see cref="VonageClient"/> ready to call the Vonage SMS API.</returns>
	private static VonageClient CreateSmsVonageClient(OpsRotaPlusVonageOptions vonageOptions)
	{
		Credentials credentials = Credentials.FromApiKeyAndSecret(vonageOptions.ApiKey, vonageOptions.ApiSecret);

		return new VonageClient(credentials);
	}

	/// <summary>
	/// Builds a <see cref="VonageClient"/> authenticated via JWT Bearer auth, for Voice operations only.
	/// </summary>
	/// <param name="vonageOptions">The validated Vonage configuration options to authenticate with.</param>
	/// <returns>A <see cref="VonageClient"/> ready to call the Vonage Voice API.</returns>
	private static VonageClient CreateVoiceVonageClient(OpsRotaPlusVonageOptions vonageOptions)
	{
		Credentials credentials = Credentials.FromAppIdAndPrivateKey(vonageOptions.ApplicationId, vonageOptions.ApplicationPrivateKey);

		return new VonageClient(credentials);
	}
}
