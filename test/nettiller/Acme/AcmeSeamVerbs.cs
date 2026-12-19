// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The verbs of the Acme package on the seams of NetTiller.Core that a package can extend: the exclusive seams of a credential domain and of the container, and the collection seams of the container and of a credential domain,
/// each written with the public feature operations of NetTiller.Core and the owner constant of this assembly.
/// </summary>
/// <remarks>
/// <para>
/// A package author copies this shape and not a verb of NetTiller.Core: a verb that wraps one of the core verbs would be recorded under the owner of the core. Each verb registers what the item owns in
/// <see cref="IFeatureBuilder.Services"/>, as the core verb of the same seam does, and hands the claim to <see cref="FeatureOperations"/> with the owner first; the log decides what the call means and writes the record and the finding.
/// </para>
/// <para>
/// Two things are not written here on purpose. The session protocol is selected with <c>UseCustomProtocol</c>, which takes an owner, and the lease store with <c>UseLeaseStore</c>, the one verb of the store seam, whose form
/// with a factory records the owner it is given; the harness of the package lists both.
/// </para>
/// </remarks>
internal static class AcmeSeamVerbs
{
	/// <summary>The kind that the key of an Acme session write gate starts with.</summary>
	internal const string WRITE_GATE_KIND = "acme-write-gate";

	/// <summary>The kind that the key of an Acme connection guard starts with.</summary>
	internal const string CONNECTION_GUARD_KIND = "acme-connection-guard";

	/// <summary>The kind that the key of an Acme approval hook starts with.</summary>
	internal const string APPROVAL_HOOK_KIND = "acme-approval-hook";

	private const string OWNER = AcmeVerbs.OWNER;

	/// <summary>Gives the descriptor of an Acme custom protocol, which logs in with a dialog in the session.</summary>
	/// <param name="name">The name of the protocol.</param>
	/// <returns>The descriptor.</returns>
	internal static TransportDescriptor DescriptorOf(string name) => new()
	{
		Key = name,
		RequiresUsername = true,
		AcceptedSecrets = TransportSecretKinds.Password,
		Login = TransportLoginStyle.InBandDialog,
	};

	/// <summary>Selects an Acme custom protocol for the credential domain of the builder, through the public verb that takes an owner.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="name">The name of the protocol.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder builder, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.UseCustomProtocol(OWNER, DescriptorOf(name), new AcmeSeamParts.AcmeTransportFactory(name));
	}

	/// <summary>Updates an Acme custom protocol that is in force in the credential domain of the builder, through the public verb that takes an owner.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="name">The name of the protocol.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UpdateAcmeProtocol(this INetTillerBuilder builder, string name)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.UpdateCustomProtocol(OWNER, name, static () => { });
	}

	/// <summary>Selects the session factory of the credential domain of the builder.</summary>
	/// <typeparam name="T">The session factory.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeSessionFactory<T>(this INetTillerBuilder builder)
		where T : class, IDeviceSessionFactory => SelectInDomain<IDeviceSessionFactory, T>(builder, FeatureSeams.SESSION_FACTORY);

	/// <summary>Selects the connect retry policy of the credential domain of the builder.</summary>
	/// <typeparam name="T">The connect retry policy.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeConnectRetryPolicy<T>(this INetTillerBuilder builder)
		where T : class, IConnectRetryPolicy => SelectInDomain<IConnectRetryPolicy, T>(builder, FeatureSeams.CONNECT_RETRY_POLICY);

	/// <summary>Selects the credential provider of the credential domain of the builder.</summary>
	/// <typeparam name="T">The credential provider.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeCredentialProvider<T>(this INetTillerBuilder builder)
		where T : class, IDeviceCredentialProvider => SelectInDomain<IDeviceCredentialProvider, T>(builder, FeatureSeams.CREDENTIAL_PROVIDER);

	/// <summary>Selects the device type detector of the credential domain of the builder.</summary>
	/// <typeparam name="T">The detector.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeDeviceTypeDetector<T>(this INetTillerBuilder builder)
		where T : class, IDeviceTypeDetector => SelectInDomain<IDeviceTypeDetector, T>(builder, FeatureSeams.DEVICE_TYPE_DETECTOR);

	/// <summary>Selects the lease coordinator of the whole container, replacing the one selected before and the store that stood behind it.</summary>
	/// <typeparam name="T">The lease coordinator.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder UseAcmeLeaseCoordinator<T>(this INetTillerBuilder builder)
		where T : class, IDeviceLeaseCoordinator
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.RemoveAll<IDeviceLeaseStore>();
		builder.Services.RemoveAll<IDeviceLeaseCoordinator>();
		builder.Services.AddSingleton<IDeviceLeaseCoordinator, T>();
		FeatureOperations.Select(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, FeatureNames.OfType(typeof(T)), FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a transcript sink to the credential domain of the builder, once.</summary>
	/// <typeparam name="T">The transcript sink.</typeparam>
	/// <param name="builder">The observability builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IObservabilityBuilder AddAcmeTranscriptSink<T>(this IObservabilityBuilder builder)
		where T : class, ISessionTranscriptSink
	{
		AddItem<ISessionTranscriptSink, T>(builder, FeatureSeams.TRANSCRIPT_SINK, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Removes a transcript sink from the credential domain of the builder, whoever added it.</summary>
	/// <typeparam name="T">The transcript sink.</typeparam>
	/// <param name="builder">The observability builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IObservabilityBuilder RemoveAcmeTranscriptSink<T>(this IObservabilityBuilder builder)
		where T : class, ISessionTranscriptSink
	{
		RemoveItem<ISessionTranscriptSink, T>(builder, FeatureSeams.TRANSCRIPT_SINK, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Adds a capability provider of the whole container, once.</summary>
	/// <typeparam name="T">The capability provider.</typeparam>
	/// <param name="builder">The capabilities builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static ICapabilitiesBuilder AddAcmeCapabilityProvider<T>(this ICapabilitiesBuilder builder)
		where T : class, IDeviceCapabilityProvider<AcmeSeamParts.AcmeFacility>
	{
		AddItem<IDeviceCapabilityProvider<AcmeSeamParts.AcmeFacility>, T>(builder, FeatureSeams.CAPABILITY_PROVIDER, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes a capability provider of the whole container, whoever added it.</summary>
	/// <typeparam name="T">The capability provider.</typeparam>
	/// <param name="builder">The capabilities builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static ICapabilitiesBuilder RemoveAcmeCapabilityProvider<T>(this ICapabilitiesBuilder builder)
		where T : class, IDeviceCapabilityProvider<AcmeSeamParts.AcmeFacility>
	{
		RemoveItem<IDeviceCapabilityProvider<AcmeSeamParts.AcmeFacility>, T>(builder, FeatureSeams.CAPABILITY_PROVIDER, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a failure classifier to the chain of the whole container, once.</summary>
	/// <typeparam name="T">The failure classifier.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder AddAcmeFailureClassifier<T>(this INetTillerBuilder builder)
		where T : class, IFailureClassifier
	{
		AddItem<IFailureClassifier, T>(builder, FeatureSeams.FAILURE_CLASSIFIER, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes a failure classifier from the chain of the whole container, whoever added it.</summary>
	/// <typeparam name="T">The failure classifier.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder RemoveAcmeFailureClassifier<T>(this INetTillerBuilder builder)
		where T : class, IFailureClassifier
	{
		RemoveItem<IFailureClassifier, T>(builder, FeatureSeams.FAILURE_CLASSIFIER, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a structured output parser to the chain of the credential domain of the builder, once.</summary>
	/// <typeparam name="T">The structured output parser.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder AddAcmeStructuredParser<T>(this INetTillerBuilder builder)
		where T : class, IStructuredOutputParser
	{
		AddItem<IStructuredOutputParser, T>(builder, FeatureSeams.STRUCTURED_PARSER, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Removes a structured output parser from the chain of the credential domain of the builder, whoever added it.</summary>
	/// <typeparam name="T">The structured output parser.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder RemoveAcmeStructuredParser<T>(this INetTillerBuilder builder)
		where T : class, IStructuredOutputParser
	{
		RemoveItem<IStructuredOutputParser, T>(builder, FeatureSeams.STRUCTURED_PARSER, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Adds a state source of the whole container, once.</summary>
	/// <typeparam name="T">The state source.</typeparam>
	/// <param name="builder">The state builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IStateBuilder AddAcmeStateSource<T>(this IStateBuilder builder)
		where T : class, IStateSource
	{
		AddItem<IStateSource, T>(builder, FeatureSeams.STATE_SOURCE, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes a state source of the whole container, whoever added it.</summary>
	/// <typeparam name="T">The state source.</typeparam>
	/// <param name="builder">The state builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IStateBuilder RemoveAcmeStateSource<T>(this IStateBuilder builder)
		where T : class, IStateSource
	{
		RemoveItem<IStateSource, T>(builder, FeatureSeams.STATE_SOURCE, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds an inventory source of the whole container, once.</summary>
	/// <typeparam name="T">The inventory source.</typeparam>
	/// <param name="builder">The state builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IStateBuilder AddAcmeInventorySource<T>(this IStateBuilder builder)
		where T : class, IDeviceInventorySource
	{
		AddItem<IDeviceInventorySource, T>(builder, FeatureSeams.INVENTORY_SOURCE, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes an inventory source of the whole container, whoever added it.</summary>
	/// <typeparam name="T">The inventory source.</typeparam>
	/// <param name="builder">The state builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IStateBuilder RemoveAcmeInventorySource<T>(this IStateBuilder builder)
		where T : class, IDeviceInventorySource
	{
		RemoveItem<IDeviceInventorySource, T>(builder, FeatureSeams.INVENTORY_SOURCE, kind: null, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a secret decoder to the credential domain of the builder, once.</summary>
	/// <typeparam name="T">The secret decoder.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder AddAcmeSecretDecoder<T>(this INetTillerBuilder builder)
		where T : class, ISecretDecoder
	{
		AddItem<ISecretDecoder, T>(builder, FeatureSeams.SECRET_DECODER, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Removes a secret decoder from the credential domain of the builder, whoever added it.</summary>
	/// <typeparam name="T">The secret decoder.</typeparam>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static INetTillerBuilder RemoveAcmeSecretDecoder<T>(this INetTillerBuilder builder)
		where T : class, ISecretDecoder
	{
		RemoveItem<ISecretDecoder, T>(builder, FeatureSeams.SECRET_DECODER, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Adds a session write gate to the governance of the container, once.</summary>
	/// <typeparam name="T">The session write gate.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmeWriteGate<T>(this IGovernanceBuilder builder)
		where T : class, ISessionWriteGate
	{
		AddItem<ISessionWriteGate, T>(builder, FeatureSeams.GOVERNANCE, WRITE_GATE_KIND, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a session write gate that was created by the host to the governance of the container, once: the second route of the verb, which is the same item as the route that takes the type.</summary>
	/// <param name="builder">The governance builder.</param>
	/// <param name="gate">The gate.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="gate"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmeWriteGate(this IGovernanceBuilder builder, ISessionWriteGate gate)
	{
		ArgumentNullException.ThrowIfNull(gate);

		AddInstance(builder, FeatureSeams.GOVERNANCE, WRITE_GATE_KIND, FeatureScope.Container, gate);
		return builder;
	}

	/// <summary>Removes a session write gate from the governance of the container, whoever added it.</summary>
	/// <typeparam name="T">The session write gate.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder RemoveAcmeWriteGate<T>(this IGovernanceBuilder builder)
		where T : class, ISessionWriteGate
	{
		RemoveItem<ISessionWriteGate, T>(builder, FeatureSeams.GOVERNANCE, WRITE_GATE_KIND, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a connection guard to the governance of the container, once.</summary>
	/// <typeparam name="T">The connection guard.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmeConnectionGuard<T>(this IGovernanceBuilder builder)
		where T : class, IConnectionGuard
	{
		AddItem<IConnectionGuard, T>(builder, FeatureSeams.GOVERNANCE, CONNECTION_GUARD_KIND, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a connection guard that was created by the host to the governance of the container, once: the second route of the verb, which is the same item as the route that takes the type.</summary>
	/// <param name="builder">The governance builder.</param>
	/// <param name="guard">The guard.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmeConnectionGuard(this IGovernanceBuilder builder, IConnectionGuard guard)
	{
		ArgumentNullException.ThrowIfNull(guard);

		AddInstance(builder, FeatureSeams.GOVERNANCE, CONNECTION_GUARD_KIND, FeatureScope.Container, guard);
		return builder;
	}

	/// <summary>Removes a connection guard from the governance of the container, whoever added it.</summary>
	/// <typeparam name="T">The connection guard.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder RemoveAcmeConnectionGuard<T>(this IGovernanceBuilder builder)
		where T : class, IConnectionGuard
	{
		RemoveItem<IConnectionGuard, T>(builder, FeatureSeams.GOVERNANCE, CONNECTION_GUARD_KIND, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds an approval hook to the governance of the container, once.</summary>
	/// <typeparam name="T">The approval hook.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder AddAcmeApprovalHook<T>(this IGovernanceBuilder builder)
		where T : class, IApprovalHook
	{
		AddItem<IApprovalHook, T>(builder, FeatureSeams.GOVERNANCE, APPROVAL_HOOK_KIND, FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes an approval hook from the governance of the container, whoever added it.</summary>
	/// <typeparam name="T">The approval hook.</typeparam>
	/// <param name="builder">The governance builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IGovernanceBuilder RemoveAcmeApprovalHook<T>(this IGovernanceBuilder builder)
		where T : class, IApprovalHook
	{
		RemoveItem<IApprovalHook, T>(builder, FeatureSeams.GOVERNANCE, APPROVAL_HOOK_KIND, FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a transport decorator to the credential domain of the builder, once.</summary>
	/// <typeparam name="T">The transport decorator.</typeparam>
	/// <param name="builder">The decorators builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IDecoratorsBuilder AddAcmeDecorator<T>(this IDecoratorsBuilder builder)
		where T : class, AcmeSeamParts.IAcmeDecorator
	{
		AddItem<AcmeSeamParts.IAcmeDecorator, T>(builder, FeatureSeams.TRANSPORT_DECORATOR, kind: null, FeatureScope.Domain);
		return builder;
	}

	/// <summary>Removes a transport decorator from the credential domain of the builder, whoever added it.</summary>
	/// <typeparam name="T">The transport decorator.</typeparam>
	/// <param name="builder">The decorators builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	internal static IDecoratorsBuilder RemoveAcmeDecorator<T>(this IDecoratorsBuilder builder)
		where T : class, AcmeSeamParts.IAcmeDecorator
	{
		RemoveItem<AcmeSeamParts.IAcmeDecorator, T>(builder, FeatureSeams.TRANSPORT_DECORATOR, kind: null, FeatureScope.Domain);
		return builder;
	}

	// An exclusive seam of a credential domain: the registration of the default builder or of its key is replaced, and the selection is recorded for the domain.
	private static INetTillerBuilder SelectInDomain<TService, TImplementation>(INetTillerBuilder builder, string seam)
		where TService : class
		where TImplementation : class, TService
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Name is null)
		{
			builder.Services.RemoveAll<TService>();
			builder.Services.AddSingleton<TService, TImplementation>();
		}
		else
		{
			builder.Services.RemoveAllKeyed<TService>(builder.Name);
			builder.Services.AddKeyedSingleton<TService, TImplementation>(builder.Name);
		}

		FeatureOperations.Select(builder, OWNER, seam, FeatureNames.OfType(typeof(TImplementation)), FeatureScope.Domain);
		return builder;
	}

	// An item of a collection: the claim comes first, and the registration is made when the claim is new and the collection does not hold the item yet. An item of a credential domain is registered under the key of the domain.
	private static void AddItem<TService, TImplementation>(IFeatureBuilder builder, string seam, string? kind, FeatureScope scope)
		where TService : class
		where TImplementation : class, TService
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? serviceKey = scope == FeatureScope.Domain ? builder.Name : null;
		if (!FeatureOperations.Add(builder, OWNER, seam, KeyOf(kind, typeof(TImplementation)), scope)
			|| AcmeVerbs.Holds(builder.Services, typeof(TService), serviceKey, typeof(TImplementation)))
		{
			return;
		}

		if (serviceKey is null)
		{
			builder.Services.AddSingleton<TService, TImplementation>();
		}
		else
		{
			builder.Services.AddKeyedSingleton<TService, TImplementation>(serviceKey);
		}
	}

	// The same claim for an item that exists already; the key is the one that the route that takes the type gives the same type.
	private static void AddInstance<TService>(IFeatureBuilder builder, string seam, string kind, FeatureScope scope, TService instance)
		where TService : class
	{
		ArgumentNullException.ThrowIfNull(builder);

		Type type = instance.GetType();
		if (!FeatureOperations.Add(builder, OWNER, seam, KeyOf(kind, type), scope)
			|| AcmeVerbs.Holds(builder.Services, typeof(TService), serviceKey: null, type))
		{
			return;
		}

		builder.Services.AddSingleton(instance);
	}

	// The removal drops the registrations first and then the claim, whoever added the item; an item that is not there is information.
	private static void RemoveItem<TService, TImplementation>(IFeatureBuilder builder, string seam, string? kind, FeatureScope scope)
		where TService : class
		where TImplementation : class, TService
	{
		ArgumentNullException.ThrowIfNull(builder);

		AcmeVerbs.RemoveRegistrations(builder.Services, typeof(TService), scope == FeatureScope.Domain ? builder.Name : null, typeof(TImplementation));
		_ = FeatureOperations.Remove(builder, OWNER, seam, KeyOf(kind, typeof(TImplementation)), scope);
	}

	// The key of an item is the name of its type, after the kind and a dot for a kind of item that shares a seam with others.
	private static string KeyOf(string? kind, Type type) => kind is null ? FeatureNames.OfType(type) : $"{kind}.{FeatureNames.OfType(type)}";
}
