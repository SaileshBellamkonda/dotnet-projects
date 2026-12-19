// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.
#pragma warning disable GBNP0003 // The tests cover the experimental endpoint protocol verbs.

using System.Reflection;
using static GoldBull.NetTiller.Acme.AcmeSeamParts;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Acme extends every seam of NetTiller.Core that a package can extend today: for each id of <see cref="FeatureSeams"/> that has a verb pair, a verb of the package puts an item in force that the container then serves, and the catalog
/// lists it under the owner of the package.
/// </summary>
/// <remarks>
/// The seams that Acme does not extend are listed with the reason, so a seam that is added to <see cref="FeatureSeams"/> fails here until a package verb covers it or the reason is written down.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcmeSeamCoverageTests
{
	// The seams that Acme does not extend with a verb of its own, each with the reason. A seam that is added to FeatureSeams fails the first test until a package verb covers it or the reason is written down.
	private static readonly Dictionary<string, string> _notExtended = new(StringComparer.Ordinal)
	{
		[FeatureSeams.DRIVER] = "covered by the driver contract: a package contributes drivers through the owner-taking verbs of the drivers builder and the driver service-provider interface, which the driver suites run",
		[FeatureSeams.PLATFORM_DATA] = "covered by the driver contract: platform data is attached to a driver with the owner-taking verbs of the drivers builder",
		[FeatureSeams.CONFIG_RULE] = "no verb pair that records the owner of a package: every public rule verb of NetTiller.Core, adding or removing, records the core as the owner; the rules that Acme adds through those verbs are run by AcmeConfigDataTests",
		[FeatureSeams.HEALTH_CHECK] = "no verb pair that records the owner of a package: AddFeatureHealthCheck takes the owner and has no remover, and the pair AddHealthChecks and RemoveHealthChecks records NetTiller.Health as the owner",
		[FeatureSeams.OUTPUT_PARSER] = "the verb that selects the output parser records nothing on the seam",
		[FeatureSeams.TEMPLATE_ENGINE] = "no verb pair of a package: an engine registers through the registration of the template API, which the template engine suites run, and its selection is recorded by the verb of the engine package",
	};

	// Each seam that Acme extends, the verb of the package that puts an item in force, the owner that the catalog lists for it, and what the container serves afterwards.
	private static readonly (string Seam, Action<INetTillerBuilder> Extend, string Owner, Func<ServiceProvider, bool> Serves)[] _extended =
	[
		(FeatureSeams.SESSION_PROTOCOL, static builder => builder.UseAcmeProtocol("acme-link"), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IDeviceTransportFactory>().Any(static factory => factory.Name == "acme-link")),
		(FeatureSeams.TRANSPORT_DECORATOR, static builder => builder.ConfigureDecorators(static scope => scope.AddAcmeDecorator<AcmeDecorator>()), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IAcmeDecorator>().Any(static item => item is AcmeDecorator)),
		(FeatureSeams.MANAGEMENT_CAPABILITY, static builder => builder.AddEndpointProtocol(AcmeFeatureVerbHarness.Owner, new() { Key = "acme-echo", DefaultPort = 7 }), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IDeviceEndpointRegistry>().TryGet("acme-echo", out _)),
		(FeatureSeams.CAPABILITY_PROVIDER, static builder => builder.ConfigureCapabilities(static scope => scope.AddAcmeCapabilityProvider<AcmeCapabilityProvider>()), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IDeviceCapabilityProvider<AcmeFacility>>().Any(static item => item is AcmeCapabilityProvider)),
		(FeatureSeams.TRANSCRIPT_SINK, static builder => builder.ConfigureObservability(static scope => scope.AddAcmeTranscriptSink<AcmeTranscriptSink>()), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<ISessionTranscriptSink>().Any(static item => item is AcmeTranscriptSink)),
		(FeatureSeams.GOVERNANCE, static builder => builder.ConfigureGovernance(static scope => scope.AddAcmeWriteGate<AcmeWriteGate>().AddAcmeConnectionGuard<AcmeConnectionGuard>().AddAcmePolicy<AcmeVerbs.AcmePolicy>().AddAcmeApprovalHook<AcmeApprovalHook>()), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<ISessionWriteGate>().Any(static item => item is AcmeWriteGate) && provider.GetServices<IConnectionGuard>().Any(static item => item is AcmeConnectionGuard) && provider.GetServices<ICommandPolicy>().Any(static item => item is AcmeVerbs.AcmePolicy) && provider.GetServices<IApprovalHook>().Any(static item => item is AcmeApprovalHook)),
		(FeatureSeams.INVENTORY_SOURCE, static builder => builder.ConfigureState(static scope => scope.AddAcmeInventorySource<AcmeInventorySource>()), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IDeviceInventorySource>().Any(static item => item is AcmeInventorySource)),
		(FeatureSeams.STATE_SOURCE, static builder => builder.ConfigureState(static scope => scope.AddAcmeStateSource<AcmeStateSource>()), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IStateSource>().Any(static item => item is AcmeStateSource)),
		(FeatureSeams.LEASE_COORDINATOR, static builder => builder.UseAcmeLeaseCoordinator<AcmeLeaseCoordinator>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IDeviceLeaseCoordinator>() is AcmeLeaseCoordinator),
		(FeatureSeams.CONNECT_RETRY_POLICY, static builder => builder.UseAcmeConnectRetryPolicy<AcmeRetryPolicy>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IConnectRetryPolicy>() is AcmeRetryPolicy),
		(FeatureSeams.SESSION_FACTORY, static builder => builder.UseAcmeSessionFactory<AcmeSessionFactory>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IDeviceSessionFactory>() is AcmeSessionFactory),
		(FeatureSeams.FAILURE_CLASSIFIER, static builder => builder.AddAcmeFailureClassifier<AcmeFailureClassifier>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IFailureClassifier>().Any(static item => item is AcmeFailureClassifier)),
		(FeatureSeams.ACTOR_PROVIDER, static builder => builder.UseAcmeActorProvider(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IActorProvider>() is AcmeVerbs.AcmeActorProvider),
		(FeatureSeams.STRUCTURED_PARSER, static builder => builder.AddAcmeStructuredParser<AcmeStructuredParser>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<IStructuredOutputParser>().Any(static item => item is AcmeStructuredParser)),
		(FeatureSeams.SECRET_DECODER, static builder => builder.AddAcmeSecretDecoder<AcmeSecretDecoder>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetServices<ISecretDecoder>().Any(static item => item is AcmeSecretDecoder)),
		(FeatureSeams.CREDENTIAL_PROVIDER, static builder => builder.UseAcmeCredentialProvider<AcmeCredentialProvider>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IDeviceCredentialProvider>() is AcmeCredentialProvider),
		(FeatureSeams.DEVICE_TYPE_DETECTOR, static builder => builder.UseAcmeDeviceTypeDetector<AcmeDetector>(), AcmeFeatureVerbHarness.Owner, static provider => provider.GetRequiredService<IDeviceTypeDetector>() is AcmeDetector),
	];

	private static string[] AllSeams => [.. typeof(FeatureSeams).GetFields(BindingFlags.Public | BindingFlags.Static)
		.Where(static constant => constant.IsLiteral && constant.FieldType == typeof(string))
		.Select(static constant => (string)constant.GetRawConstantValue()!)
		.Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that every seam of NetTiller.Core is either extended by Acme or listed with the reason it is not.
	/// </summary>
	[Fact]
	public void EverySeamOfTheCore_IsExtendedByAcme_OrListedWithAReason()
	{
		// Arrange
		string[] accounted = [.. _extended.Select(static row => row.Seam).Concat(_notExtended.Keys).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(AllSeams, accounted);
		Assert.Equal(_extended.Length, _extended.Select(static row => row.Seam).Distinct(StringComparer.Ordinal).Count());
		Assert.All(_notExtended.Values, static reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
	}

	/// <summary>
	/// Verifies that the verb of Acme for each seam puts an item in force that the container serves, and that the catalog lists it under the owner of the package.
	/// </summary>
	[Fact]
	public void EverySeamAcmeExtends_ServesTheItemOfAcme_AfterItsVerbRan()
	{
		foreach ((string seam, Action<INetTillerBuilder> extend, string owner, Func<ServiceProvider, bool> serves) in _extended)
		{
			// Arrange
			ServiceCollection services = new();
			extend(services.AddNetTillerWithDefaultDrivers());

			// Act
			using ServiceProvider provider = services.BuildServiceProvider();
			FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
			List<FeatureRecord> acme = [.. catalog.Effective.Where(record => record.Seam == seam && record.Owner == owner)];

			// Assert
			Assert.True(serves(provider), $"The container serves nothing of Acme on the seam '{seam}'.");
			Assert.True(acme.Count > 0, $"The catalog lists nothing under the owner '{owner}' on the seam '{seam}'.");
			Assert.DoesNotContain(catalog.Findings, finding => finding.Seam == seam && finding.Severity == FeatureSeverity.Problem);
		}
	}

	/// <summary>
	/// Verifies that the lease store that Acme selects with the one verb of the store seam is the store that stands behind the coordinator, and that the catalog lists it on the seam of the coordinator under the owner of the core.
	/// </summary>
	[Fact]
	public void UseLeaseStore_WithAnAcmeStore_ServesTheStoreBehindTheCoordinator_UnderTheOwnerOfTheCore()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseStore<AcmeLeaseStore>();

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureRecord store = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Seam == FeatureSeams.LEASE_COORDINATOR);

		// Assert
		Assert.IsType<AcmeLeaseStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		Assert.NotNull(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(nameof(AcmeLeaseStore), store.Key);
		Assert.Equal(AcmeFeatureVerbHarness.CoreOwner, store.Owner);
	}

	/// <summary>
	/// Verifies that the descriptor that Acme builds for its custom protocol states how the login is made and names a protocol of its own.
	/// </summary>
	[Fact]
	public void TheCustomProtocolOfAcme_StatesItsLoginStyle_AndNamesAProtocolOfItsOwn()
	{
		// Act
		TransportDescriptor descriptor = AcmeSeamVerbs.DescriptorOf("acme-link");

		// Assert
		Assert.Equal(TransportLoginStyle.InBandDialog, descriptor.Login);
		Assert.Equal("acme-link", descriptor.Key);
	}
}
