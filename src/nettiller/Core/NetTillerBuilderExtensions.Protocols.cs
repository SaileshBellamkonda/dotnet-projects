// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public static partial class NetTillerBuilderExtensions
{
	/// <summary>Uses a transport factory as the session protocol of this credential domain, in place of the protocol the domain had.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly, for example <c>GoldBull.NetTiller.Protocol.Ssh</c>; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="descriptor">The description of the protocol. Its <see cref="TransportDescriptor.Key"/> names the protocol: the key of the protocol and the name of the transport factory that serves it.</param>
	/// <param name="factory">The factory that opens the connections. If its <see cref="IDeviceTransportFactory.Name"/> differs from the key of <paramref name="descriptor"/>, it is registered under that name.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="descriptor"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name; the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// <b>One session protocol per credential domain.</b> The call removes every transport factory, every descriptor and every <see cref="ISecretsContributor"/> that the credential domain of the builder has, whoever registered them, and
	/// registers the factory and the descriptor: repeating the call leaves one registration of each, and selecting another protocol replaces the first, so a domain never holds two. A keyed builder registers the factory and the descriptor
	/// for its service key only; the credential domains select independently, and a fleet that speaks two protocols uses one credential domain for each. The descriptor is read for the domain that registered it and for no other: a keyed
	/// domain without a selection has none, and does not use the one of the default domain. What is shared by every domain stays: the capability providers, the option validators and the named options of a package that was added before
	/// are inert while their protocol is not the one of the domain. The factory instance is owned by the caller and is not disposed by the container.
	/// </para>
	/// <para>
	/// <b>Secrets of the protocol.</b> The call registers no <see cref="ISecretsContributor"/>: a protocol that holds secrets the layers above Core must remove from the text they return registers its contributor for the domain after this
	/// call (unkeyed for the default domain, keyed by <see cref="IFeatureBuilder.Name"/> otherwise), because the call removes the contributors the domain had with the protocol they belonged to. A protocol without such secrets registers none.
	/// </para>
	/// <para>
	/// <b>The consent.</b> The call is the consent of the host to use the protocol: no option decides it and no name is filtered out, so the factory is used for the credential domain whatever its name is. A package cannot make a domain
	/// use its protocol, because the domain has the protocol of a package only when the host selects it with the verb of that package.
	/// </para>
	/// <para>
	/// <b>The feature log.</b> The selection is recorded for the credential domain of the builder, on the session-protocol seam, with the key of the descriptor as the key and <paramref name="owner"/> as the owner: selected when the domain had no
	/// protocol, replaced when it did, which is information and not a problem, whoever made the earlier selection. A package whose own verb recorded an addition of the same name in the credential domain has claimed it; a selection
	/// of that name takes the claim over without a finding, so the host can replace the transport of a package with its own. An addition of the name by another owner after this call is a problem, because two sources would
	/// supply one protocol.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseCustomProtocol(this INetTillerBuilder builder, string owner, TransportDescriptor descriptor, IDeviceTransportFactory factory)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(factory);
		FeatureNames.Require(owner, nameof(owner));

		string name = descriptor.Key;
		IDeviceTransportFactory named = NameProtocol(name, factory);
		RemoveProtocolRegistrations(builder);
		if (builder.Name is null)
		{
			builder.Services.AddSingleton(named);
			builder.Services.AddSingleton(descriptor);
		}
		else
		{
			builder.Services.AddKeyedSingleton(builder.Name, named);
			builder.Services.AddKeyedSingleton(builder.Name, descriptor);
		}

		RecordProtocolSelection(builder, owner, name);
		return builder;
	}

	/// <summary>Uses a transport factory that the container creates as the session protocol of this credential domain, in place of the protocol the domain had.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly, for example <c>GoldBull.NetTiller.Protocol.Ssh</c>; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="descriptor">The description of the protocol. Its <see cref="TransportDescriptor.Key"/> names the protocol: the key of the protocol and the name of the transport factory that serves it.</param>
	/// <param name="factory">Creates the factory from the service provider, once, when the container first resolves it; a
	/// protocol whose options come from the container uses this form. If the name of the created factory differs from the
	/// key of <paramref name="descriptor"/>, it is registered under that name.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="descriptor"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name; the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of
	/// <see cref="UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, IDeviceTransportFactory)"/>: one session
	/// protocol per credential domain, a descriptor for each domain, the removal of the secrets contributors of the domain,
	/// the gate for custom names, and the record in the feature log. The difference
	/// is the owner of the factory: the container creates it, so it disposes a factory that implements <see cref="IDisposable"/> with the service provider.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseCustomProtocol(this INetTillerBuilder builder, string owner, TransportDescriptor descriptor, Func<IServiceProvider, IDeviceTransportFactory> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(factory);

		return builder.UseCustomProtocol(owner, descriptor, static _ => null, factory);
	}

	/// <summary>Uses a transport factory that the container creates as the session protocol of this credential domain, with a default port that the container reads when it first needs the descriptor.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly, for example <c>GoldBull.NetTiller.Protocol.Ssh</c>; one to 64 letters, digits, dots, hyphens or underscores.</param>
	/// <param name="descriptor">The description of the protocol. Its <see cref="TransportDescriptor.Key"/> names the
	/// protocol (the key of the protocol and the name of the transport factory that serves it); its
	/// <see cref="TransportDescriptor.DefaultPort"/> is the default port when <paramref name="defaultPort"/> names
	/// none.</param>
	/// <param name="defaultPort">Reads the default port that replaces <see cref="TransportDescriptor.DefaultPort"/> of
	/// <paramref name="descriptor"/>, for example from the options of the credential domain, or returns
	/// <see langword="null"/> to keep the port of the descriptor. It runs once, when the container first resolves the
	/// descriptor, with the service provider of the container.</param>
	/// <param name="factory">Creates the factory from the service provider, once, when the container first resolves it. If the name of the created factory differs from the key of <paramref name="descriptor"/>, it is registered under that name.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="descriptor"/>, <paramref name="defaultPort"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name; the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of
	/// <see cref="UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, IDeviceTransportFactory)"/>: one session
	/// protocol per credential domain, a descriptor for each domain, the removal of the secrets contributors of the domain,
	/// the gate for custom names, and the record in the feature log. The difference
	/// is the default port: a protocol that lets the host configure it declares its own constant in <paramref name="descriptor"/> and reads the configured override in <paramref name="defaultPort"/>, so the core holds no port number and the precedence is the
	/// override, then the constant, then no default.
	/// </para>
	/// <para>
	/// The descriptor is registered as a factory of the container, and the container creates it once, when the first service of the credential domain that needs it is resolved (the client, the endpoint resolver). The port is therefore read once and not
	/// followed afterwards, and an exception of <paramref name="defaultPort"/> (for example the failure of the options validation of the protocol) is thrown by that first resolution. A port outside 1 to 65535 is refused there with the fixed text of
	/// <see cref="TransportDescriptor.DefaultPort"/>. A value of <see langword="null"/> never removes the default of <paramref name="descriptor"/>; a protocol without a default port declares none in <paramref name="descriptor"/> and returns <see langword="null"/>.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseCustomProtocol(this INetTillerBuilder builder, string owner, TransportDescriptor descriptor, Func<IServiceProvider, int?> defaultPort, Func<IServiceProvider, IDeviceTransportFactory> factory)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(defaultPort);
		ArgumentNullException.ThrowIfNull(factory);
		FeatureNames.Require(owner, nameof(owner));

		string name = descriptor.Key;
		RemoveProtocolRegistrations(builder);
		if (builder.Name is null)
		{
			builder.Services.AddSingleton<IDeviceTransportFactory>(provider => NameProtocol(name, factory(provider)));
			builder.Services.AddSingleton(provider => WithDefaultPort(descriptor, defaultPort(provider)));
		}
		else
		{
			builder.Services.AddKeyedSingleton<IDeviceTransportFactory>(builder.Name, (provider, _) => NameProtocol(name, factory(provider)));
			builder.Services.AddKeyedSingleton(builder.Name, (provider, _) => WithDefaultPort(descriptor, defaultPort(provider)));
		}

		RecordProtocolSelection(builder, owner, name);
		return builder;
	}

	/// <summary>Changes the session protocol that is in force in this credential domain, in place.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="owner">The package that supplies the verb: a constant, the full name of its assembly; it is the actor that is recorded and never a filter.</param>
	/// <param name="name">The name of the protocol: the <see cref="TransportDescriptor.Key"/> of the descriptor that selected it (1 to 32 letters, digits or hyphens, starting with a letter), folded to lower case before it is judged.</param>
	/// <param name="update">The change; it runs once, right away, only when the protocol is in force in the credential domain, and typically configures the options of the protocol.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/>, <paramref name="name"/> or <paramref name="update"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> is not a valid name, or <paramref name="name"/> is not the name of a protocol (the grammar of <see cref="TransportDescriptor.Key"/>, which no protocol can leave); the message never repeats the value.</exception>
	/// <remarks>
	/// <para>
	/// An update is recorded for the credential domain of the builder, on the session-protocol seam, as updated, and it keeps the selection in force. When the protocol is not in force in the domain, because none was selected or
	/// because another protocol replaced it, the call is a problem with fixed text, <paramref name="update"/> does not run and nothing is recorded as updated: a verb that the host called must not do nothing without saying so. The
	/// problem fails the start of the host. An exception of <paramref name="update"/> reaches the caller and is not rolled back.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UpdateCustomProtocol(this INetTillerBuilder builder, string owner, string name, Action update)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(update);
		FeatureNames.Require(owner, nameof(owner));
		ArgumentNullException.ThrowIfNull(name);

		// The protocol in force is recorded under its key, which has a narrower grammar than a name of the feature log and is lower case, so the name is folded first and then judged by the grammar of a key.
		if (FeatureOperations.Update(builder, owner, FeatureSeams.SESSION_PROTOCOL, ProtocolKeys.Require(ProtocolKeys.Fold(name), nameof(name)), FeatureScope.Domain))
		{
			update();
		}

		return builder;
	}
}
