// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Extension methods that add the NETCONF protocol to a credential domain of a NetTiller registration.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 7589 sections 2 and 7 (NETCONF over TLS, mutual authentication, port 6513); the registration is none (GoldBull design).</para>
/// <para>
/// NETCONF is an endpoint protocol: it is offered beside the session protocol of the domain and selects none. The verb records itself for the credential domain of the builder on the management-capability seam, with the key
/// <c>netconf-tls</c> and the name of this assembly as the owner. The client authenticates with the client certificate of the credentials of a call.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseNetConfProtocol(options => options.RequestTimeout = TimeSpan.FromSeconds(60));
/// </code>
/// </example>
public static class NetConfBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Protocol.NetConf";

	/// <summary>Adds NETCONF over TLS to the credential domain, with programmatic options.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configure">An optional callback that configures <see cref="NetConfOptions"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Calling the method again for the same domain adds nothing further and runs both callbacks in order.</remarks>
	public static INetTillerBuilder UseNetConfProtocol(this INetTillerBuilder builder, Action<NetConfOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		OptionsBuilder<NetConfOptions> options = AddOptionsFor(builder);
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		return Add(builder);
	}

	/// <summary>Adds NETCONF over TLS to the credential domain, binding its options from a configuration section.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configurationSectionName">The configuration section name, for example <c>NetTiller:NetConf</c>.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, invalid options fail application start instead of their first use.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionName"/> is <see langword="null"/> or blank.</exception>
	/// <remarks>The container must provide <c>IConfiguration</c>.</remarks>
	public static INetTillerBuilder UseNetConfProtocol(this INetTillerBuilder builder, string configurationSectionName, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		OptionsBuilder<NetConfOptions> options = AddOptionsFor(builder).BindConfiguration(configurationSectionName);
		if (validateOptionsOnStart)
		{
			_ = options.ValidateOnStart();
		}

		return Add(builder);
	}

	/// <summary>Changes the NETCONF options of a credential domain that has the protocol.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">The change to <see cref="NetConfOptions"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// NETCONF has to be a protocol of the credential domain: otherwise the call is a problem of the feature log (it fails the start of the host), and <paramref name="configure"/> does not run. The capacity and the lease group of
	/// the protocol are changed with the <c>UpdateEndpointProtocol</c> verb of the core.
	/// </remarks>
	public static INetTillerBuilder UpdateNetConfProtocol(this INetTillerBuilder builder, Action<NetConfOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

#pragma warning disable GBNP0003 // changing a registered protocol is experimental
		return builder.UpdateEndpointProtocol(OWNER, NetConfOptions.PROTOCOL_KEY, _ => AddOptionsFor(builder).Configure(configure));
#pragma warning restore GBNP0003
	}

	private static OptionsBuilder<NetConfOptions> AddOptionsFor(INetTillerBuilder builder) => builder.Services.AddOptions<NetConfOptions>(builder.Name);

	// The validator is shared by the container and the client belongs to the domain; each is registered once however often the verbs are called.
	private static INetTillerBuilder Add(INetTillerBuilder builder)
	{
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetConfOptions>, NetConfOptionsValidator>());
		builder.Services.TryAddKeyedSingleton<INetConfClient>(builder.Name, static (provider, key) => new NetConfClient(provider, (string?)key));

		return builder.AddEndpointProtocol(OWNER, NetConfDescriptor.Instance);
	}
}
