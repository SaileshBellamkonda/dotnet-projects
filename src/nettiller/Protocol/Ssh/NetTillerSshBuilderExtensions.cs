// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Core.Files;
using GoldBull.Ssh.Client.Features;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Extension methods that select the SSH transport as the session protocol of a credential domain of a NetTiller registration.
/// </summary>
/// <remarks>
/// <para>
/// NetTiller itself speaks no wire protocol: a device connects over SSH only when this package selects SSH for the credential domain. Without it, a connection attempt fails with a
/// <see cref="DeviceUnsupportedException"/> whose fixed text points at the <c>Use...Protocol</c> verbs. <c>UseSshProtocol</c> registers the <see cref="IDeviceTransportFactory"/> named <see cref="SshOptions.PROTOCOL_KEY"/> together with the <see cref="TransportDescriptor"/> of SSH, the
/// <see cref="ISecretsContributor"/> that supplies the password, the private key and the key passphrase of the jump host to the layers that scrub secrets from the text they return, the
/// <c>IDeviceCapabilityProvider&lt;ISshChannelProvider&gt;</c> that hands the channels of a connection to NETCONF, the <c>IDeviceCapabilityProvider&lt;IDeviceChannelProvider&gt;</c> that offers
/// the same connection through the experimental, protocol-neutral channel contract of <c>NetTiller.Core</c>, the <c>IDeviceCapabilityProvider&lt;IFileTransferProvider&gt;</c> that
/// transfers files with SCP over an exec channel of that connection, and the <see cref="SshOptions"/> of the credential domain. The descriptor carries the default port of SSH, <see cref="SshOptions.DEFAULT_PORT"/>, or the <see cref="SshOptions.DefaultPort"/> of the options of the domain, which is read once when the descriptor is first resolved. It registers the options validator and the three capability providers, which the
/// container shares, and selects the protocol with
/// <see cref="NetTillerBuilderExtensions.UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, Func{IServiceProvider, IDeviceTransportFactory})"/>, the verb every protocol uses. The transport primitives it builds on (the read
/// inbox, the bounded closer, the disposal sequence and the start-bounded file transfer contract of <c>NetTiller.Core</c>) are public types that a protocol package of a third party has as well; the host-key pin lookup is
/// internal to this package.
/// </para>
/// <para>
/// <b>One session protocol per credential domain.</b> Selecting SSH replaces the protocol the domain had, for example Telnet, with its factory, descriptor and secrets contributor, and calling <c>UseSshProtocol</c> again for the same domain leaves one registration of each; the option callbacks run in the order of the calls. The capability providers, the option validators and the named options are shared by the container and stay while another protocol is selected: they
/// answer for SSH connections only. A fleet that speaks SSH to some devices and Telnet to others uses one keyed credential domain (<see cref="IFeatureBuilder.Name"/>) for each protocol: a domain with a service key gets a
/// factory registered under that key and options of the same name, so each domain has its own host-key pins and jump host, and the default domain registers an unkeyed factory.
/// </para>
/// <para>
/// <b>The feature log.</b> Each verb records itself for the credential domain of the builder on the session-protocol seam, with the protocol name <c>ssh</c> as the key and the name of this assembly as the owner:
/// <c>UseSshProtocol</c> as selected, or as replaced (information) when the domain had a protocol, and <c>UpdateSshProtocol</c> as updated, or as a problem when SSH is not the protocol of the domain.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseSshProtocol("NetTiller:Ssh");
/// </code>
/// </example>
public static class NetTillerSshBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Protocol.Ssh";

	/// <summary>Selects SSH as the session protocol of the credential domain, with programmatic options.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configure">An optional callback that configures <see cref="SshOptions"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The options are validated when they are first used, which is when the client of the credential domain is first resolved (the descriptor of the protocol carries <see cref="SshOptions.DefaultPort"/>, read once) and again each time a connection is opened; every problem is reported at once. Calling the method again for the same domain keeps one factory and runs both callbacks in order. The call
	/// <c>UseSshProtocol(null)</c> binds to this overload.
	/// </remarks>
	public static INetTillerBuilder UseSshProtocol(this INetTillerBuilder builder, Action<SshOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		OptionsBuilder<SshOptions> options = AddOptionsFor(builder);
		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		return Select(builder);
	}

	/// <summary>Selects SSH as the session protocol of the credential domain, binding its options from a configuration section.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configurationSectionName">The configuration section name, for example <c>NetTiller:Ssh</c>.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, invalid options fail application start instead of the first connection.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionName"/> is <see langword="null"/> or blank.</exception>
	/// <remarks>
	/// The container must provide <c>IConfiguration</c>. A host-key pin in configuration uses the <c>host@port</c> key form, because <c>:</c> separates the levels of a configuration path.
	/// </remarks>
	public static INetTillerBuilder UseSshProtocol(this INetTillerBuilder builder, string configurationSectionName, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(configurationSectionName);

		OptionsBuilder<SshOptions> options = AddOptionsFor(builder).BindConfiguration(configurationSectionName);
		if (validateOptionsOnStart)
		{
			_ = options.ValidateOnStart();
		}

		return Select(builder);
	}

	/// <summary>Changes the options of the SSH protocol that is selected for the credential domain.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configure">A callback that configures <see cref="SshOptions"/>; it runs after the callbacks of the calls before it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// SSH has to be the protocol of the credential domain: when none was selected or another protocol replaced it, the call is a problem of the feature log (it fails the start of the host), and
	/// <paramref name="configure"/> does not run.
	/// </remarks>
	public static INetTillerBuilder UpdateSshProtocol(this INetTillerBuilder builder, Action<SshOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		return builder.UpdateCustomProtocol(OWNER, SshOptions.PROTOCOL_KEY, () => _ = AddOptionsFor(builder).Configure(configure));
	}

	/// <summary>Changes the SSH client of the SSH protocol that is selected for the credential domain, for example to add algorithms that older devices need.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <param name="configure">A callback that registers what it needs on the client of the domain; it runs at once, during registration.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Every credential domain has an SSH client of its own, so what is added here reaches this domain only. The client offers modern algorithms. A device that needs more is served by a package the
	/// application references: <c>GoldBull.Ssh.Algorithms.Legacy</c> (<c>ssh-rsa</c>, CBC ciphers, <c>hmac-sha1</c>) or <c>GoldBull.Ssh.Algorithms.BouncyCastle</c> (finite field Diffie-Hellman,
	/// curve25519 and Ed25519), added with <c>configure</c>.
	/// </para>
	/// <para>
	/// SSH has to be the protocol of the credential domain: when none was selected or another protocol replaced it, the call is a problem of the feature log (it fails the start of the host), and
	/// <paramref name="configure"/> does not run.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// services.AddNetTiller("NetTiller")
	///     .UseSshProtocol("NetTiller:Ssh")
	///     .UpdateSshClient(ssh => ssh.ConfigureAlgorithms(algorithms => algorithms.AddLegacyAlgorithms("MyApplication")));
	/// </code>
	/// </example>
	public static INetTillerBuilder UpdateSshClient(this INetTillerBuilder builder, Action<ISshClientBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		return builder.UpdateCustomProtocol(OWNER, SshOptions.PROTOCOL_KEY, () => configure(SshClientStack.Register(builder.Services, builder.Name)));
	}

	private static OptionsBuilder<SshOptions> AddOptionsFor(INetTillerBuilder builder) => builder.Services.AddOptions<SshOptions>(builder.Name);

	// The options validator and the capability providers are shared by the container, and each is registered once however often the verb is called. The selection removes every factory of the domain and registers the one
	// that belongs to the selection, so SSH selected again after another protocol replaced it has its factory back.
	private static INetTillerBuilder Select(INetTillerBuilder builder)
	{
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SshOptions>, SshOptionsValidator>());

		// The first two providers are stateless and shared: they answer null for a lease that is not on an SSH connection of this package, and offer the same connection as SSH channels and as neutral channels. The third
		// is SCP over an exec channel of that connection: the file channel of a transfer.
		_ = builder.ConfigureCapabilities(static capabilities => capabilities
			.AddCapabilityProvider<ISshChannelProvider, SshChannelCapabilityProvider>()
			.AddCapabilityProvider<IDeviceChannelProvider, SshDeviceChannelCapabilityProvider>()
			.AddCapabilityProvider<IFileTransferProvider, ScpCapabilityProvider>());

		// The selection removes the secrets contributors of the domain with the protocol they belonged to, so the contributor of SSH is registered after it. It reads the options of the domain each time it is asked, in the
		// way the factory does; the default domain has the default name, and its registration has no service key.
		string name = builder.Name ?? Options.DefaultName;
		string? domain = builder.Name;
		_ = SshClientStack.Register(builder.Services, domain);
		_ = builder.UseCustomProtocol(
			OWNER,
			SshTransportFactory.Descriptor,
			provider => provider.GetRequiredService<IOptionsMonitor<SshOptions>>().Get(name).DefaultPort,
			provider => new SshTransportFactory(() => provider.GetRequiredService<IOptionsMonitor<SshOptions>>().Get(name), SshClientStack.Resolve(provider, domain)));
		_ = builder.Services.AddKeyedSingleton<ISecretsContributor>(builder.Name, (provider, _) => new SshSecretsContributor(() => provider.GetRequiredService<IOptionsMonitor<SshOptions>>().Get(name)));
		return builder;
	}
}
