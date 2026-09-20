// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Extension methods that select the Telnet transport as the session protocol of a credential domain of a NetTiller registration.
/// </summary>
/// <remarks>
/// <para>
/// NetTiller itself speaks no wire protocol: a device connects over Telnet only when this package selects Telnet for the credential domain <i>and</i> <see cref="TelnetOptions.Allow"/> is set. Selecting the
/// transport does not switch it on; without the opt-in a connection attempt is refused with a <see cref="DeviceUnsupportedException"/> before any socket is opened. Without this package at all, the
/// refusal is the fixed text that points at the <c>Use...Protocol</c> verbs. <c>UseTelnetProtocol</c> registers the <see cref="TelnetOptions"/> of the credential domain and its validator, and selects the protocol, with the <see cref="TransportDescriptor"/> of Telnet (its default port is <see cref="TelnetOptions.DEFAULT_PORT"/>, or the <see cref="TelnetOptions.DefaultPort"/> of the options of the domain, read once when the descriptor is first resolved), with
/// <see cref="NetTillerBuilderExtensions.UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, Func{IServiceProvider, IDeviceTransportFactory})"/>, the verb every protocol uses. The package offers no facility to a device lease: a Telnet
/// connection has no channels to hand out, and a file transfer over Telnet is refused by the client before it asks.
/// </para>
/// <para>
/// <b>One session protocol per credential domain.</b> Selecting Telnet replaces the protocol the domain had, for example SSH, with its factory, descriptor and secrets contributor (Telnet registers no <see cref="ISecretsContributor"/> of its own,
/// because its options hold no secret), and calling <c>UseTelnetProtocol</c> again for the same domain leaves one factory registration; the option callbacks run in the order of the calls. A fleet that speaks SSH to some devices and Telnet to others uses one keyed credential domain (<see cref="IFeatureBuilder.Name"/>) for each protocol:
/// a domain with a service key gets a factory registered under that key and options of the same name, and the default domain registers an unkeyed factory.
/// </para>
/// <para>
/// <b>The feature log.</b> The verb records itself for the credential domain of the builder on the session-protocol seam, with the protocol name <c>telnet</c> as the key and the name of this assembly as the owner:
/// as selected, or as replaced (information) when the domain had a protocol.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseTelnetProtocol(options => options.Allow = true);
/// </code>
/// </example>
public static class NetTillerTelnetBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Protocol.Telnet";

	/// <summary>Selects Telnet as the session protocol of the credential domain, with programmatic options.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configure">An optional callback that configures <see cref="TelnetOptions"/>; <c>options.Allow = true</c> switches Telnet on.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Calling the method again for the same domain keeps one factory and runs both callbacks in order.</remarks>
	public static INetTillerBuilder UseTelnetProtocol(this INetTillerBuilder builder, Action<TelnetOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		OptionsBuilder<TelnetOptions> options = AddOptionsFor(builder);
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		return Select(builder);
	}

	/// <summary>Selects Telnet as the session protocol of the credential domain, binding its options from a configuration section.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configurationSectionName">The configuration section name, for example <c>NetTiller:Telnet</c>.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, invalid options fail application start instead of the first use of the credential domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionName"/> is <see langword="null"/> or blank.</exception>
	/// <remarks>The container must provide <c>IConfiguration</c>. Without <paramref name="validateOptionsOnStart"/> the options are validated when they are first used, which is when the client, the endpoint resolver or a step class of the credential domain is first resolved (the descriptor of the protocol carries <see cref="TelnetOptions.DefaultPort"/>, read once).</remarks>
	public static INetTillerBuilder UseTelnetProtocol(this INetTillerBuilder builder, string configurationSectionName, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		OptionsBuilder<TelnetOptions> options = AddOptionsFor(builder).BindConfiguration(configurationSectionName);
		if (validateOptionsOnStart)
		{
			_ = options.ValidateOnStart();
		}

		return Select(builder);
	}

	private static OptionsBuilder<TelnetOptions> AddOptionsFor(INetTillerBuilder builder) =>
		builder.Name is null ? builder.Services.AddOptions<TelnetOptions>() : builder.Services.AddOptions<TelnetOptions>(builder.Name);

	// The options validator is shared by the container and is registered once however often the verb is called. The selection removes every factory of the domain and registers the one that belongs to the selection, so Telnet selected
	// again after another protocol replaced it has its factory back.
	private static INetTillerBuilder Select(INetTillerBuilder builder)
	{
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TelnetOptions>, TelnetOptionsValidator>());

		if (builder.Name is not { } domain)
		{
			return builder.UseCustomProtocol(
				OWNER,
				TelnetTransportFactory.Descriptor,
				static provider => provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.DefaultPort,
				static provider => new TelnetTransportFactory(() => provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue));
		}

		return builder.UseCustomProtocol(
			OWNER,
			TelnetTransportFactory.Descriptor,
			provider => provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().Get(domain).DefaultPort,
			provider => new TelnetTransportFactory(() => provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().Get(domain)));
	}
}
