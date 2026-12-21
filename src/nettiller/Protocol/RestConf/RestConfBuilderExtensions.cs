// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Extension methods that add the RESTCONF protocol to a credential domain of a NetTiller registration.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 2 (HTTPS, port 443); the registration is none (GoldBull design).</para>
/// <para>
/// RESTCONF is an endpoint protocol: it is offered beside the session protocol of the domain and selects none, so a device can be reached over a command-line protocol and over RESTCONF. The verb records itself for the credential
/// domain of the builder on the management-capability seam, with the key <c>restconf</c> and the name of this assembly as the owner.
/// </para>
/// <para>
/// <b>Order.</b> Selecting a session protocol removes the secrets contributors of the domain, so call the verb of the session protocol before <c>UseRestConfProtocol</c>, or call <c>UseRestConfProtocol</c> again after it.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseRestConfProtocol(options => options.RootPath = "/restconf");
/// </code>
/// </example>
public static class RestConfBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Protocol.RestConf";

	/// <summary>Adds RESTCONF to the credential domain, with programmatic options.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configure">An optional callback that configures <see cref="RestConfOptions"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Calling the method again for the same domain adds nothing further and runs both callbacks in order.</remarks>
	public static INetTillerBuilder UseRestConfProtocol(this INetTillerBuilder builder, Action<RestConfOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		OptionsBuilder<RestConfOptions> options = AddOptionsFor(builder);
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		return Add(builder);
	}

	/// <summary>Adds RESTCONF to the credential domain, binding its options from a configuration section.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configurationSectionName">The configuration section name, for example <c>NetTiller:RestConf</c>.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, invalid options fail application start instead of their first use.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionName"/> is <see langword="null"/> or blank.</exception>
	/// <remarks>The container must provide <c>IConfiguration</c>.</remarks>
	public static INetTillerBuilder UseRestConfProtocol(this INetTillerBuilder builder, string configurationSectionName, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		OptionsBuilder<RestConfOptions> options = AddOptionsFor(builder).BindConfiguration(configurationSectionName);
		if (validateOptionsOnStart)
		{
			_ = options.ValidateOnStart();
		}

		return Add(builder);
	}

	/// <summary>Changes the RESTCONF options of a credential domain that has the protocol.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">The change to <see cref="RestConfOptions"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// RESTCONF has to be a protocol of the credential domain: otherwise the call is a problem of the feature log (it fails the start of the host), and <paramref name="configure"/> does not run. The capacity and the lease group of
	/// the protocol are changed with the <c>UpdateEndpointProtocol</c> verb of the core.
	/// </remarks>
	public static INetTillerBuilder UpdateRestConfProtocol(this INetTillerBuilder builder, Action<RestConfOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

#pragma warning disable GBNP0003 // changing a registered protocol is experimental
		return builder.UpdateEndpointProtocol(OWNER, RestConfOptions.PROTOCOL_KEY, _ => AddOptionsFor(builder).Configure(configure));
#pragma warning restore GBNP0003
	}

	private static OptionsBuilder<RestConfOptions> AddOptionsFor(INetTillerBuilder builder) => builder.Services.AddOptions<RestConfOptions>(builder.Name);

	// The validator is shared by the container and the contributor and the client belong to the domain; each is registered once however often the verb is called.
	private static INetTillerBuilder Add(INetTillerBuilder builder)
	{
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RestConfOptions>, RestConfOptionsValidator>());

		string name = builder.Name ?? Options.DefaultName;
		AddSecretsContributor(builder);

		builder.Services.TryAddKeyedSingleton<IRestConfClient>(builder.Name, static (provider, key) => new RestConfClient(provider, (string?)key));

		return builder.AddEndpointProtocol(OWNER, RestConfDescriptor.Instance);
	}

	// Selecting a session protocol removes every contributor of the domain, so a repeat asks whether the registered one is still there. A factory registration shows no implementation type, so the domain keeps the descriptor.
	private static void AddSecretsContributor(INetTillerBuilder builder)
	{
		bool registered = builder.Services.Any(service => service.ServiceType == typeof(SecretsRegistration) && Equals(service.ServiceKey, builder.Name)
			&& (service.IsKeyedService ? service.KeyedImplementationInstance : service.ImplementationInstance) is SecretsRegistration registration
			&& builder.Services.Contains(registration.Contributor));
		if (registered)
		{
			return;
		}

		string name = builder.Name ?? Options.DefaultName;
		ServiceDescriptor contributor = ServiceDescriptor.KeyedSingleton<ISecretsContributor>(
			builder.Name,
			(provider, _) => new RestConfSecretsContributor(() => provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(name)));
		builder.Services.Add(contributor);
		_ = builder.Services.AddKeyedSingleton(builder.Name, new SecretsRegistration(contributor));
	}

	private sealed record SecretsRegistration(ServiceDescriptor Contributor);
}
