// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using GoldBull.NetTiller.TestKit.Contracts;
using static GoldBull.NetTiller.Acme.AcmeSeamParts;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The harness of the Acme package for the feature-verb contract of NetTiller.TestKit: the verbs of the package on each seam of NetTiller.Core that a package can extend, with the owner that every record and finding of those verbs must
/// carry, and what the package does besides calling verbs (it reserves a block of log-event ids, which one set of the harness names).
/// </summary>
/// <remarks>
/// <para>
/// A package copies this shape: one <see cref="FeatureVerbSet"/> for each seam, the owner written test-side as the name of the assembly (the scenarios use no reflection), and a way to create a builder and to read the catalog the way a
/// host does. Two sets are written with the verbs of NetTiller.Core and record the owner of the core, as a package that calls them does: the selection of a session protocol, which takes the owner of the package as an argument and so records
/// it, and the selection of the lease store, which the one verb of the store seam makes.
/// </para>
/// </remarks>
internal sealed class AcmeFeatureVerbHarness : IFeatureVerbContractHarness
{
	// The kinds that the keys of the Acme governance items start with: the kind, a dot and the name of the type.
	private const string POLICY_KIND = "acme-policy";

	/// <summary>Gets the owner that the verbs of the package record: the name of this assembly, read here and not from the constant the verbs use, so that a verb that records another owner is caught.</summary>
	/// <value>The simple name of this assembly.</value>
	internal static string Owner => typeof(AcmeVerbs).Assembly.GetName().Name!;

	/// <summary>Gets the owner that the verbs of NetTiller.Core record, which the lease store verb of the core records for the item of the package.</summary>
	/// <value>The simple name of the assembly of NetTiller.Core.</value>
	internal static string CoreOwner => typeof(NetTillerBuilderExtensions).Assembly.GetName().Name!;

	/// <summary>Gets the verb sets of the package, which the tests of the suite also break on purpose.</summary>
	/// <value>One set for each seam that the package extends.</value>
	internal static IReadOnlyList<FeatureVerbSet> Sets { get; } =
	[
		// The exclusive seams of the credential domain.
		new()
		{
			Seam = FeatureSeams.SESSION_PROTOCOL,
			Scope = FeatureScope.Domain,
			Owner = Owner,
			Keys = ["acme-link", "acme-other-link"],
			Use = static (builder, key) => builder.UseAcmeProtocol(key),
			Update = static (builder, key) => builder.UpdateAcmeProtocol(key),
			Owns = static (services, key, domain) => HoldsFactory(services, key, domain),
		},
		DomainSet(FeatureSeams.SESSION_FACTORY, typeof(IDeviceSessionFactory), nameof(AcmeSessionFactory), nameof(AcmeOtherSessionFactory), static builder => builder.UseAcmeSessionFactory<AcmeSessionFactory>(), static builder => builder.UseAcmeSessionFactory<AcmeOtherSessionFactory>()),
		DomainSet(FeatureSeams.CONNECT_RETRY_POLICY, typeof(IConnectRetryPolicy), nameof(AcmeRetryPolicy), nameof(AcmeOtherRetryPolicy), static builder => builder.UseAcmeConnectRetryPolicy<AcmeRetryPolicy>(), static builder => builder.UseAcmeConnectRetryPolicy<AcmeOtherRetryPolicy>()),
		DomainSet(FeatureSeams.CREDENTIAL_PROVIDER, typeof(IDeviceCredentialProvider), nameof(AcmeCredentialProvider), nameof(AcmeOtherCredentialProvider), static builder => builder.UseAcmeCredentialProvider<AcmeCredentialProvider>(), static builder => builder.UseAcmeCredentialProvider<AcmeOtherCredentialProvider>()),
		DomainSet(FeatureSeams.DEVICE_TYPE_DETECTOR, typeof(IDeviceTypeDetector), nameof(AcmeDetector), nameof(AcmeOtherDetector), static builder => builder.UseAcmeDeviceTypeDetector<AcmeDetector>(), static builder => builder.UseAcmeDeviceTypeDetector<AcmeOtherDetector>()),

		// The exclusive seams of the whole container: the actor provider, the lease coordinator, and the lease store that stands behind the coordinator and is selected with the verb of the core.
		new()
		{
			Seam = FeatureSeams.ACTOR_PROVIDER,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [nameof(AcmeVerbs.AcmeActorProvider), nameof(AcmeVerbs.AcmeOtherActorProvider)],
			Use = Choose(nameof(AcmeVerbs.AcmeActorProvider), static builder => builder.UseAcmeActorProvider<AcmeVerbs.AcmeActorProvider>(), static builder => builder.UseAcmeActorProvider<AcmeVerbs.AcmeOtherActorProvider>()),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IActorProvider), kind: null, key),
		},
		new()
		{
			Seam = FeatureSeams.LEASE_COORDINATOR,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [nameof(AcmeLeaseCoordinator), nameof(AcmeOtherLeaseCoordinator)],
			Use = Choose(nameof(AcmeLeaseCoordinator), static builder => builder.UseAcmeLeaseCoordinator<AcmeLeaseCoordinator>(), static builder => builder.UseAcmeLeaseCoordinator<AcmeOtherLeaseCoordinator>()),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IDeviceLeaseCoordinator), kind: null, key),
		},
		new()
		{
			Seam = FeatureSeams.LEASE_COORDINATOR,
			Scope = FeatureScope.Container,
			Owner = CoreOwner,
			Keys = [nameof(AcmeLeaseStore), nameof(AcmeOtherLeaseStore)],
			Use = Choose(nameof(AcmeLeaseStore), static builder => builder.UseLeaseStore<AcmeLeaseStore>(), static builder => builder.UseLeaseStore<AcmeOtherLeaseStore>()),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IDeviceLeaseStore), kind: null, key),
		},

		// The collection seams of the credential domain.
		new()
		{
			Seam = FeatureSeams.TRANSCRIPT_SINK,
			Scope = FeatureScope.Domain,
			Owner = Owner,
			Keys = [nameof(AcmeTranscriptSink), nameof(AcmeOtherTranscriptSink)],
			Add = Choose(nameof(AcmeTranscriptSink), static builder => builder.ConfigureObservability(static scope => scope.AddAcmeTranscriptSink<AcmeTranscriptSink>()), static builder => builder.ConfigureObservability(static scope => scope.AddAcmeTranscriptSink<AcmeOtherTranscriptSink>())),
			Remove = Choose(nameof(AcmeTranscriptSink), static builder => builder.ConfigureObservability(static scope => scope.RemoveAcmeTranscriptSink<AcmeTranscriptSink>()), static builder => builder.ConfigureObservability(static scope => scope.RemoveAcmeTranscriptSink<AcmeOtherTranscriptSink>())),
			Owns = static (services, key, domain) => HoldsInDomain(services, typeof(ISessionTranscriptSink), key, domain),
		},
		new()
		{
			Seam = FeatureSeams.STRUCTURED_PARSER,
			Scope = FeatureScope.Domain,
			Owner = Owner,
			Keys = [nameof(AcmeStructuredParser), nameof(AcmeOtherStructuredParser)],
			Add = Choose(nameof(AcmeStructuredParser), static builder => builder.AddAcmeStructuredParser<AcmeStructuredParser>(), static builder => builder.AddAcmeStructuredParser<AcmeOtherStructuredParser>()),
			Remove = Choose(nameof(AcmeStructuredParser), static builder => builder.RemoveAcmeStructuredParser<AcmeStructuredParser>(), static builder => builder.RemoveAcmeStructuredParser<AcmeOtherStructuredParser>()),
			Owns = static (services, key, domain) => HoldsInDomain(services, typeof(IStructuredOutputParser), key, domain),
		},
		new()
		{
			Seam = FeatureSeams.SECRET_DECODER,
			Scope = FeatureScope.Domain,
			Owner = Owner,
			Keys = [nameof(AcmeSecretDecoder), nameof(AcmeOtherSecretDecoder)],
			Add = Choose(nameof(AcmeSecretDecoder), static builder => builder.AddAcmeSecretDecoder<AcmeSecretDecoder>(), static builder => builder.AddAcmeSecretDecoder<AcmeOtherSecretDecoder>()),
			Remove = Choose(nameof(AcmeSecretDecoder), static builder => builder.RemoveAcmeSecretDecoder<AcmeSecretDecoder>(), static builder => builder.RemoveAcmeSecretDecoder<AcmeOtherSecretDecoder>()),
			Owns = static (services, key, domain) => HoldsInDomain(services, typeof(ISecretDecoder), key, domain),
		},
		new()
		{
			Seam = FeatureSeams.TRANSPORT_DECORATOR,
			Scope = FeatureScope.Domain,
			Owner = Owner,
			Keys = [nameof(AcmeDecorator), nameof(AcmeOtherDecorator)],
			Add = Choose(nameof(AcmeDecorator), static builder => builder.ConfigureDecorators(static scope => scope.AddAcmeDecorator<AcmeDecorator>()), static builder => builder.ConfigureDecorators(static scope => scope.AddAcmeDecorator<AcmeOtherDecorator>())),
			Remove = Choose(nameof(AcmeDecorator), static builder => builder.ConfigureDecorators(static scope => scope.RemoveAcmeDecorator<AcmeDecorator>()), static builder => builder.ConfigureDecorators(static scope => scope.RemoveAcmeDecorator<AcmeOtherDecorator>())),
			Owns = static (services, key, domain) => HoldsInDomain(services, typeof(IAcmeDecorator), key, domain),
		},

		// The collection seams of the whole container.
		new()
		{
			Seam = FeatureSeams.CAPABILITY_PROVIDER,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [nameof(AcmeCapabilityProvider), nameof(AcmeOtherCapabilityProvider)],
			Add = Choose(nameof(AcmeCapabilityProvider), static builder => builder.ConfigureCapabilities(static scope => scope.AddAcmeCapabilityProvider<AcmeCapabilityProvider>()), static builder => builder.ConfigureCapabilities(static scope => scope.AddAcmeCapabilityProvider<AcmeOtherCapabilityProvider>())),
			Remove = Choose(nameof(AcmeCapabilityProvider), static builder => builder.ConfigureCapabilities(static scope => scope.RemoveAcmeCapabilityProvider<AcmeCapabilityProvider>()), static builder => builder.ConfigureCapabilities(static scope => scope.RemoveAcmeCapabilityProvider<AcmeOtherCapabilityProvider>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IDeviceCapabilityProvider<AcmeFacility>), kind: null, key),
		},
		new()
		{
			Seam = FeatureSeams.FAILURE_CLASSIFIER,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [nameof(AcmeFailureClassifier), nameof(AcmeOtherFailureClassifier)],
			Add = Choose(nameof(AcmeFailureClassifier), static builder => builder.AddAcmeFailureClassifier<AcmeFailureClassifier>(), static builder => builder.AddAcmeFailureClassifier<AcmeOtherFailureClassifier>()),
			Remove = Choose(nameof(AcmeFailureClassifier), static builder => builder.RemoveAcmeFailureClassifier<AcmeFailureClassifier>(), static builder => builder.RemoveAcmeFailureClassifier<AcmeOtherFailureClassifier>()),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IFailureClassifier), kind: null, key),
		},
		new()
		{
			Seam = FeatureSeams.STATE_SOURCE,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [nameof(AcmeStateSource), nameof(AcmeOtherStateSource)],
			Add = Choose(nameof(AcmeStateSource), static builder => builder.ConfigureState(static scope => scope.AddAcmeStateSource<AcmeStateSource>()), static builder => builder.ConfigureState(static scope => scope.AddAcmeStateSource<AcmeOtherStateSource>())),
			Remove = Choose(nameof(AcmeStateSource), static builder => builder.ConfigureState(static scope => scope.RemoveAcmeStateSource<AcmeStateSource>()), static builder => builder.ConfigureState(static scope => scope.RemoveAcmeStateSource<AcmeOtherStateSource>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IStateSource), kind: null, key),
		},
		new()
		{
			Seam = FeatureSeams.INVENTORY_SOURCE,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [nameof(AcmeInventorySource), nameof(AcmeOtherInventorySource)],
			Add = Choose(nameof(AcmeInventorySource), static builder => builder.ConfigureState(static scope => scope.AddAcmeInventorySource<AcmeInventorySource>()), static builder => builder.ConfigureState(static scope => scope.AddAcmeInventorySource<AcmeOtherInventorySource>())),
			Remove = Choose(nameof(AcmeInventorySource), static builder => builder.ConfigureState(static scope => scope.RemoveAcmeInventorySource<AcmeInventorySource>()), static builder => builder.ConfigureState(static scope => scope.RemoveAcmeInventorySource<AcmeOtherInventorySource>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IDeviceInventorySource), kind: null, key),
		},

		// The governance items, one set for each kind of item: the command policy (whose set also names the block of log-event ids of the package), the session write gate and the connection guard (each added as a type and as an instance), and the approval hook.
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [POLICY_KIND + "." + nameof(AcmeVerbs.AcmePolicy), POLICY_KIND + "." + nameof(AcmeVerbs.AcmeOtherPolicy)],
			Add = Choose(POLICY_KIND + "." + nameof(AcmeVerbs.AcmePolicy), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmePolicy<AcmeVerbs.AcmePolicy>()), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmePolicy<AcmeVerbs.AcmeOtherPolicy>())),
			Remove = Choose(POLICY_KIND + "." + nameof(AcmeVerbs.AcmePolicy), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmePolicy<AcmeVerbs.AcmePolicy>()), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmePolicy<AcmeVerbs.AcmeOtherPolicy>())),
			Update = Choose(POLICY_KIND + "." + nameof(AcmeVerbs.AcmePolicy), static builder => builder.ConfigureGovernance(static scope => scope.UpdateAcmePolicy<AcmeVerbs.AcmePolicy>()), static builder => builder.ConfigureGovernance(static scope => scope.UpdateAcmePolicy<AcmeVerbs.AcmeOtherPolicy>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(ICommandPolicy), POLICY_KIND, key),
			LogBlock = AcmeLogBlock.Block,
			LogEventIds = [AcmeLogBlock.WIDGET_SHOWN, AcmeLogBlock.WIDGET_REFUSED],
		},
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [AcmeSeamVerbs.WRITE_GATE_KIND + "." + nameof(AcmeWriteGate), AcmeSeamVerbs.WRITE_GATE_KIND + "." + nameof(AcmeOtherWriteGate)],
			Add = Choose(AcmeSeamVerbs.WRITE_GATE_KIND + "." + nameof(AcmeWriteGate), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeWriteGate<AcmeWriteGate>()), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeWriteGate<AcmeOtherWriteGate>())),
			AddOverload = Choose(AcmeSeamVerbs.WRITE_GATE_KIND + "." + nameof(AcmeWriteGate), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeWriteGate(new AcmeWriteGate())), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeWriteGate(new AcmeOtherWriteGate()))),
			Remove = Choose(AcmeSeamVerbs.WRITE_GATE_KIND + "." + nameof(AcmeWriteGate), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmeWriteGate<AcmeWriteGate>()), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmeWriteGate<AcmeOtherWriteGate>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(ISessionWriteGate), AcmeSeamVerbs.WRITE_GATE_KIND, key),
		},
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [AcmeSeamVerbs.CONNECTION_GUARD_KIND + "." + nameof(AcmeConnectionGuard), AcmeSeamVerbs.CONNECTION_GUARD_KIND + "." + nameof(AcmeOtherConnectionGuard)],
			Add = Choose(AcmeSeamVerbs.CONNECTION_GUARD_KIND + "." + nameof(AcmeConnectionGuard), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeConnectionGuard<AcmeConnectionGuard>()), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeConnectionGuard<AcmeOtherConnectionGuard>())),
			AddOverload = Choose(AcmeSeamVerbs.CONNECTION_GUARD_KIND + "." + nameof(AcmeConnectionGuard), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeConnectionGuard(new AcmeConnectionGuard())), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeConnectionGuard(new AcmeOtherConnectionGuard()))),
			Remove = Choose(AcmeSeamVerbs.CONNECTION_GUARD_KIND + "." + nameof(AcmeConnectionGuard), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmeConnectionGuard<AcmeConnectionGuard>()), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmeConnectionGuard<AcmeOtherConnectionGuard>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IConnectionGuard), AcmeSeamVerbs.CONNECTION_GUARD_KIND, key),
		},
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Owner = Owner,
			Keys = [AcmeSeamVerbs.APPROVAL_HOOK_KIND + "." + nameof(AcmeApprovalHook), AcmeSeamVerbs.APPROVAL_HOOK_KIND + "." + nameof(AcmeOtherApprovalHook)],
			Add = Choose(AcmeSeamVerbs.APPROVAL_HOOK_KIND + "." + nameof(AcmeApprovalHook), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeApprovalHook<AcmeApprovalHook>()), static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeApprovalHook<AcmeOtherApprovalHook>())),
			Remove = Choose(AcmeSeamVerbs.APPROVAL_HOOK_KIND + "." + nameof(AcmeApprovalHook), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmeApprovalHook<AcmeApprovalHook>()), static builder => builder.ConfigureGovernance(static scope => scope.RemoveAcmeApprovalHook<AcmeOtherApprovalHook>())),
			Owns = static (services, key, _) => HoldsUnkeyed(services, typeof(IApprovalHook), AcmeSeamVerbs.APPROVAL_HOOK_KIND, key),
		},
	];

	/// <inheritdoc/>
	public IReadOnlyList<FeatureVerbSet> VerbSets => Sets;

	/// <inheritdoc/>
	public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

	/// <inheritdoc/>
	public FeatureCatalog ReadCatalog(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	// The verb of a set takes the key of the item: the first key calls the first verb, any other key the second.
	private static Action<INetTillerBuilder, string> Choose(string firstKey, Action<INetTillerBuilder> first, Action<INetTillerBuilder> second) =>
		(builder, key) =>
		{
			if (string.Equals(key, firstKey, StringComparison.Ordinal))
			{
				first(builder);
			}
			else
			{
				second(builder);
			}
		};

	// An exclusive seam of the credential domain, selected with a verb of the package.
	private static FeatureVerbSet DomainSet(string seam, Type serviceType, string firstKey, string secondKey, Action<INetTillerBuilder> first, Action<INetTillerBuilder> second) => new()
	{
		Seam = seam,
		Scope = FeatureScope.Domain,
		Owner = Owner,
		Keys = [firstKey, secondKey],
		Use = Choose(firstKey, first, second),
		Owns = (services, key, domain) => HoldsInDomain(services, serviceType, key, domain),
	};

	// The probe of what an item of the whole container owns: a registration of the service without a service key whose implementation carries the name in the key (the key of a governance item is its kind, a dot and the name of its type).
	private static bool HoldsUnkeyed(IServiceCollection services, Type serviceType, string? kind, string key) =>
		services.Any(descriptor => descriptor.ServiceType == serviceType
			&& !descriptor.IsKeyedService
			&& string.Equals(kind is null ? ImplementationName(descriptor) : kind + "." + ImplementationName(descriptor), key, StringComparison.Ordinal));

	// The probe of what an item of a credential domain owns: a registration without a service key for the default domain, and one under the service key for a keyed domain.
	private static bool HoldsInDomain(IServiceCollection services, Type serviceType, string key, string? domain) =>
		services.Any(descriptor => descriptor.ServiceType == serviceType
			&& descriptor.IsKeyedService == (domain is not null)
			&& (domain is null || string.Equals(descriptor.ServiceKey as string, domain, StringComparison.Ordinal))
			&& string.Equals(ImplementationName(descriptor), key, StringComparison.Ordinal));

	// A protocol owns the factory of the domain that carries its name: an unkeyed factory for the default domain, a factory under the service key for a keyed one.
	private static bool HoldsFactory(IServiceCollection services, string key, string? domain) =>
		services.Any(descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory)
			&& descriptor.IsKeyedService == (domain is not null)
			&& (domain is null || string.Equals(descriptor.ServiceKey as string, domain, StringComparison.Ordinal))
			&& (descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance) is IDeviceTransportFactory factory
			&& string.Equals(factory.Name, key, StringComparison.OrdinalIgnoreCase));

	private static string? ImplementationName(ServiceDescriptor descriptor) =>
		(descriptor.IsKeyedService
			? descriptor.KeyedImplementationType ?? descriptor.KeyedImplementationInstance?.GetType()
			: descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType())?.Name;
}
