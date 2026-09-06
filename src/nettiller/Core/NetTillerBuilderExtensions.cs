// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Extension methods that customize a NetTiller registration returned by <c>AddNetTiller</c>.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="INetTillerBuilder"/>: they let a host customize a registration in a chain after
/// <c>AddNetTiller</c> without the builder interface growing. Each method registers services in <see cref="IFeatureBuilder.Services"/> and returns the builder.
/// </para>
/// <para>
/// When the builder is keyed (<see cref="IFeatureBuilder.Name"/> is not <see langword="null"/>), the output parser and the credential provider are registered for that
/// service key only, so credential domains do not leak into one another. <see cref="ConfigureDrivers"/>, <see cref="UseLeaseCoordinator{T}"/> and <see cref="UseActorProvider{T}"/> are the exceptions: the drivers,
/// the lease coordinator and the actor provider are shared by every credential domain, and so are the operation filters of <see cref="GovernanceBuilderExtensions.AddOperationFilter{T}"/>.
/// </para>
/// </remarks>
public static class NetTillerBuilderExtensions
{
	/// <summary>Opens the scope of the device drivers and the data attached to them, and runs a callback against it.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="configure">A callback that receives the drivers scope; the verbs that add, remove and update drivers, and attach data to them, are extension methods on <see cref="IDriversBuilder"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs before this method returns, so the calls apply in the order they are written, and an exception from the callback reaches the caller unchanged: what the callback did before it threw stays done. The drivers
	/// are one set for the container, shared by every credential domain: the verbs of every builder (keyed or not) apply, in call order, to a model that starts with the built-in drivers, and the container builds its
	/// driver registry from the model the first time the registry is resolved, so a verb that is called after that is not seen. Without any call the registry holds the built-in drivers that <c>AddNetTiller</c> seeded the model with. If the
	/// application registers its own <see cref="DeviceDriverRegistry"/>, that registration is kept and the model is ignored; the verbs record what they did in the feature log, so the validation of the options reports the
	/// operations that the registry leaves unused.
	/// </para>
	/// <para>
	/// The registry creates a new driver for every session, so the factory of a driver must create a new instance. A host changes the factory of a driver that is there already, which keeps what hangs on it, with the
	/// <c>Update</c> primitive of the drivers scope; the package of a vendor that has a setting offers a verb for it, so the host rarely writes the factory itself:
	/// </para>
	/// <code>
	/// private const string OWNER = "Contoso.Hosting";
	///
	/// services.AddNetTiller("NetTiller")
	///     .ConfigureDrivers(static drivers => drivers.Update(
	///         OWNER,
	///         "contoso_os",
	///         static definition => definition with { Factory = static _ => new ContosoOsDriver { ConfigCommand = "show configuration" } }));
	/// </code>
	/// <para>
	/// A host that only calls <c>AddNetTillerSteps</c> (the workflow worker) does not get the builder back: call <c>AddNetTiller</c> and
	/// <c>ConfigureDrivers</c> separately, before or after it; the verbs apply to the one set of drivers every credential domain shares.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder ConfigureDrivers(this INetTillerBuilder builder, Action<IDriversBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		configure(new DriversBuilder(builder.Services, builder.Name));
		return builder;
	}

	/// <summary>Uses <typeparamref name="T"/> to parse command output into structured records.</summary>
	/// <typeparam name="T">The parser implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Replaces an existing <see cref="ICliOutputParser"/> registration for the same scope. A keyed builder registers the parser
	/// for its service key only; a client without a keyed parser falls back to the default (unkeyed) one. Register the parser
	/// before or after <c>UseTextExtractTemplates</c>: this method always wins. A keyed builder also settles the problem that a keyed template engine and a keyed template provider of the same credential domain wrote when they both
	/// wanted its parser, because the parser that this method chooses replaces both.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseOutputParser<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, ICliOutputParser
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<ICliOutputParser>();
			builder.Services.AddSingleton<ICliOutputParser, T>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<ICliOutputParser>(builder.Name);
			builder.Services.AddKeyedSingleton<ICliOutputParser, T>(builder.Name);
			TemplateEngineRegistration.SettleTakenParser(builder.Services, builder.Name);
		}

		return builder;
	}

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

	/// <summary>Uses <typeparamref name="T"/> to look up device credentials on demand, for example in a secret vault.</summary>
	/// <typeparam name="T">The provider implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Replaces an existing <see cref="IDeviceCredentialProvider"/> registration of the same credential domain. A keyed builder
	/// registers the provider for its service key only, and a keyed client never falls back to the default provider, so
	/// credential domains cannot leak into one another. Credentials from the provider are used unless
	/// <see cref="DeviceTarget.Credentials"/> is set, and replace the <see cref="NetTillerOptions"/> credentials entirely.
	/// </para>
	/// <para>
	/// <b>The feature log.</b> The provider is exclusive in its credential domain, and the domains select independently: the selection is recorded for the domain of the builder, under the owner of NetTiller.Core, and a
	/// second selection in the same domain replaces the first, which is information and not a problem.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseCredentialProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IDeviceCredentialProvider
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IDeviceCredentialProvider>();
			builder.Services.AddSingleton<IDeviceCredentialProvider, T>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<IDeviceCredentialProvider>(builder.Name);
			builder.Services.AddKeyedSingleton<IDeviceCredentialProvider, T>(builder.Name);
		}

		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.CREDENTIAL_PROVIDER, FeatureNames.OfType(typeof(T)), FeatureScope.Domain);
		return builder;
	}

	/// <summary>Uses <typeparamref name="T"/> as the lease coordinator that limits the sessions to a device, in place of the in-process default.</summary>
	/// <typeparam name="T">The coordinator implementation; it is created by the container as a singleton.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Shared by every credential domain.</b> The coordinator counts the sessions of a device, not of a credential domain, so a keyed builder registers the same single coordinator as the default one and no domain has
	/// one of its own. The registration replaces the in-process default, which is then not created, and the client still reaches the coordinator through the wrapper that counts its slots for the health checks
	/// of the health package (<c>AddHealthChecks</c>).
	/// </para>
	/// <para>
	/// <b>Last registration wins</b>, as for <see cref="UseCredentialProvider{T}"/> and
	/// <see cref="UseCustomProtocol(INetTillerBuilder, string, TransportDescriptor, IDeviceTransportFactory)"/>: a
	/// coordinator that the host registered in the service collection, before or after <c>AddNetTiller</c>, is replaced
	/// by this call, and a later call replaces this one. The selection is recorded in the feature log for the whole container, under the owner of NetTiller.Core, with the name of the type as the key. A later selection from the
	/// same builder is information (the last one wins), whoever made the earlier one. A later selection from another builder, the default one or one with a service key, is a conflict that only the order of the calls would
	/// settle, so it is reported instead, with fixed text, among the failures of the validation of <see cref="NetTillerOptions"/> (<c>ValidateOnStart</c> fails the host start; otherwise the first use of the client throws an
	/// <see cref="OptionsValidationException"/>); the container keeps the last registration. The same coordinator selected from two builders is a conflict too: select it from one builder only. The in-process coordinator that the first
	/// <c>AddNetTiller</c> lists as the default of the library is not a selection of a builder: the first selection of a host, from the default builder or from a keyed one, replaces it without a finding.
	/// </para>
	/// <para>
	/// A coordinator must keep the contract of <see cref="IDeviceLeaseCoordinator"/>; the lease coordinator scenarios of
	/// <c>NetTiller.Testing</c> (<c>LeaseCoordinatorContractScenarios</c>, run through a test adapter such as the
	/// <c>LeaseCoordinatorContractTests</c> of the repository test kit) check it. This call is for a coordinator
	/// that a package or the host provides, for example one that shares the limit between processes. A coordinator that keeps its leases in a shared store is chosen by choosing the store instead
	/// (<see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}"/>, or the verb of a package that supplies a store): the container has one of the two, so this call also removes any store, and a store
	/// selected later replaces this coordinator.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseLeaseCoordinator<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IDeviceLeaseCoordinator
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.RemoveAll<IDeviceLeaseStore>();
		builder.Services.RemoveAll<IDeviceLeaseCoordinator>();
		builder.Services.AddSingleton<IDeviceLeaseCoordinator, T>();
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Uses <paramref name="coordinator"/> as the lease coordinator that limits the sessions to a device, in place of the in-process default.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="coordinator">The coordinator; the container uses this instance and does not dispose it.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="coordinator"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of <see cref="UseLeaseCoordinator{T}"/>: the coordinator is shared by every credential domain, replaces the default and any earlier registration, and a selection from a second builder is reported
	/// as a problem. The feature log records the name of the type of the instance, so two instances of one type are one key; the instance is owned by the caller.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseLeaseCoordinator(this INetTillerBuilder builder, IDeviceLeaseCoordinator coordinator)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(coordinator);

		builder.Services.RemoveAll<IDeviceLeaseStore>();
		builder.Services.RemoveAll<IDeviceLeaseCoordinator>();
		builder.Services.AddSingleton(coordinator);
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(coordinator.GetType()), FeatureScope.Container);
		return builder;
	}

	/// <summary>Uses the in-process coordinator as the lease coordinator that limits the sessions to a device, which is the coordinator a container has until another one is selected.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The in-process coordinator counts the sessions of a device inside one process. It is one of the default groups that <c>AddNetTiller</c> applies, and it is exclusive: there is no verb that removes it, and
	/// <see cref="RemoveDefaults"/> leaves it alone; a host replaces it by selecting another coordinator (<see cref="UseLeaseCoordinator{T}"/>, <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}"/>). This verb goes the other way: it
	/// selects the in-process coordinator again after a package or the host selected another one.
	/// </para>
	/// <para>
	/// The rules are those of <see cref="UseLeaseCoordinator{T}"/>: the coordinator is shared by every credential domain, the call removes any other coordinator and any lease store, the last selection wins, and a selection from a second
	/// builder is reported as a problem. The selection is recorded in the feature log under the owner of NetTiller.Core, with the name of the type of the coordinator as the key; a later selection of another coordinator replaces it, which is information. Called after the defaults,
	/// this verb takes the place of the default that the catalog lists for the same coordinator, as a replacement without a finding.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseInProcessLeases(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.RemoveAll<IDeviceLeaseStore>();
		builder.Services.RemoveAll<IDeviceLeaseCoordinator>();
		builder.Services.AddSingleton<IDeviceLeaseCoordinator>(DefaultGroups.CreateInProcessLeases);
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(typeof(InProcessDeviceLeaseCoordinator)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes the default groups of NetTiller.Core that can be removed that way from the whole container and from the credential domain of this builder.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>The defaults.</b> The first <c>AddNetTiller</c> of a service collection applies the default groups of NetTiller.Core once. Every later call applies nothing again, whoever makes it (the workflow steps and the durable task activities call
	/// <c>AddNetTiller</c> themselves), so a group that was removed never comes back, and a verb of the host that was called after the defaults was applied wins whichever package called <c>AddNetTiller</c> first. A group of the container is applied
	/// once for the collection; a group of a credential domain is applied once for each service key, the default domain being one of them.
	/// </para>
	/// <para>
	/// <b>What this verb removes.</b> The groups that can be removed this way: the groups of the container, which belong to every credential domain, and the groups of the credential domain of this builder, which for the default builder is the
	/// default domain only. A domain that is added later with another key gets its own groups, as the first call for a key always does; call this verb on the builder of that key to remove them as well. Each group is removed by its own remover, so
	/// a group that is already gone reports that as the remove verbs do, and a group that the host added back with its own verb is removed again by a later call. The built-in redaction rules are left alone, and no verb removes them.
	/// </para>
	/// <para>
	/// <b>What it never touches.</b> The validators of the options, the options, <see cref="TimeProvider"/>, the telemetry, the generic driver and the other services that <c>AddNetTiller</c> registers are not groups, and neither are the exclusive
	/// defaults (the signature detector and the in-process lease: select another detector or coordinator instead), every
	/// other group that has no remover (such a group goes only with its own verb, where it has one), the built-in redaction
	/// rules (which cannot be removed), the health checks and the file inventory
	/// (they are opt-in, so they are absent until their verbs are called).
	/// </para>
	/// <para>
	/// This verb belongs to the whole container: called from the builder of a credential domain it also removes the groups of the container, so the feature log records that it applies to every domain. A package or the host that registered
	/// its own service before <c>AddNetTiller</c> keeps it, because a default group never replaces a registration that is there already.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder RemoveDefaults(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		DefaultSet.Find(builder.Services)?.Remove(builder);
		return builder;
	}

		/// <summary>Uses <typeparamref name="T"/> as the provider that tells who is calling when neither the target nor an ambient scope names the actor.</summary>
	/// <typeparam name="T">The provider implementation; it is created by the container as a singleton, so it must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Shared by every credential domain.</b> The provider answers for the whole container, so a keyed builder registers the same single provider as the default one and no domain has one of its own. The client asks it
	/// once for each call, when the target names no actor and no <see cref="ActorScope"/> is active (see <see cref="IActorProvider"/> for the contract); with no provider the actor of such a call is <see langword="null"/>.
	/// </para>
	/// <para>
	/// <b>Exclusive, last registration wins</b>, as for <see cref="UseLeaseCoordinator{T}"/>: a provider that the host registered in the service collection is replaced by this call, and a later call replaces this one. The selection is
	/// recorded in the feature log for the whole container, under the owner of NetTiller.Core, with the name of the type as the key. A later selection from the same builder is information (the last one wins); one from another builder,
	/// the default one or one with a service key, is a conflict that only the order of the calls would settle, so it is reported as a problem among the failures of the validation of <see cref="NetTillerOptions"/>.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseActorProvider<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(this INetTillerBuilder builder)
		where T : class, IActorProvider
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.RemoveAll<IActorProvider>();
		builder.Services.AddSingleton<IActorProvider, T>();
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.ACTOR_PROVIDER, FeatureNames.OfType(typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Uses <paramref name="provider"/> as the provider that tells who is calling when neither the target nor an ambient scope names the actor.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="provider">The provider; the container uses this instance and does not dispose it, and it must be safe for concurrent calls.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="provider"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The rules are those of <see cref="UseActorProvider{T}"/>: the provider is shared by every credential domain, replaces any earlier registration, and a selection from a second builder is reported as a problem. The feature
	/// log records the name of the type of the instance, so two instances of one type are one key; the instance is owned by the caller.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UseActorProvider(this INetTillerBuilder builder, IActorProvider provider)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(provider);

		builder.Services.RemoveAll<IActorProvider>();
		builder.Services.AddSingleton(provider);
		FeatureOperations.Select(builder, FeatureOwners.CORE, FeatureSeams.ACTOR_PROVIDER, FeatureNames.OfType(provider.GetType()), FeatureScope.Container);
		return builder;
	}

	// A port that is read from the options replaces the one of the descriptor; none keeps the descriptor itself, so the instance a host passed is the instance the container serves.
	private static TransportDescriptor WithDefaultPort(TransportDescriptor descriptor, int? port) =>
		port is { } value && value != descriptor.DefaultPort ? descriptor with { DefaultPort = value } : descriptor;

	private static IDeviceTransportFactory NameProtocol(string name, IDeviceTransportFactory factory)
	{
		ArgumentNullException.ThrowIfNull(factory);

		return string.Equals(factory.Name, name, StringComparison.OrdinalIgnoreCase) ? factory : new RenamedTransportFactory(name, factory);
	}

	// A credential domain has one session protocol, so the factories, the descriptors and the secrets contributors of the domain go, whoever registered them. The unkeyed ones belong to the default domain and the keyed ones to the
	// domain of their service key.
	private static void RemoveProtocolRegistrations(INetTillerBuilder builder)
	{
		if (builder.Name is null)
		{
			builder.Services.RemoveAll<IDeviceTransportFactory>();
			builder.Services.RemoveAll<TransportDescriptor>();
			builder.Services.RemoveAll<ISecretsContributor>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<IDeviceTransportFactory>(builder.Name);
			builder.Services.RemoveAllKeyed<TransportDescriptor>(builder.Name);
			builder.Services.RemoveAllKeyed<ISecretsContributor>(builder.Name);
		}
	}

	// A package whose own verb added the name to the feature log has claimed it with an Add record. Such a claim is not a selection, so a selection of the same name takes it over and writes no finding; any other
	// item that the selection replaces is a protocol that was in force, which is reported as information by the selection of the feature log.
	private static void RecordProtocolSelection(INetTillerBuilder builder, string owner, string name)
	{
		FeatureRecord selection = new(FeatureSeams.SESSION_PROTOCOL, name, FeatureAction.Selected, FeatureScope.Domain, builder.Name, owner);
		IReadOnlyList<FeatureRecord> superseded = FeatureLog.For(builder.Services).Superseded(selection);
		if (superseded.All(item => item.Action == FeatureAction.Added && string.Equals(item.Key, name, StringComparison.OrdinalIgnoreCase)))
		{
			_ = builder.RecordFeature(FeatureSeams.SESSION_PROTOCOL, name, FeatureAction.Selected, FeatureScope.Domain, owner);
			return;
		}

		FeatureOperations.Select(builder, owner, FeatureSeams.SESSION_PROTOCOL, name, FeatureScope.Domain);
	}
}
