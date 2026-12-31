// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.Gnmi;

/// <summary>
/// Tests of the verb of the gNMI package: it adds the <c>gnmi</c> endpoint protocol beside the session protocol of the credential domain and records itself in the feature log under the name of the assembly.
/// </summary>
public sealed class GnmiProtocolVerbTests
{
	private const string GNMI_OWNER = "GoldBull.NetTiller.Protocol.Gnmi";

	private const string KEY = "gnmi";

	private const string LAB = "lab";

	private static List<FeatureRecord> History(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().History.Where(static record => record.Seam == FeatureSeams.MANAGEMENT_CAPABILITY && record.Key == KEY)];

	private static List<FeatureFinding> Findings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.MANAGEMENT_CAPABILITY)];

	private static IDeviceEndpointRegistry Registry(ServiceProvider provider, string? domain) =>
		domain is null ? provider.GetRequiredService<IDeviceEndpointRegistry>() : provider.GetRequiredKeyedService<IDeviceEndpointRegistry>(domain);

	/// <summary>
	/// Verifies that the owner the verb records is the full name of the assembly that defines it.
	/// </summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssemblyThatDefinesTheVerb()
	{
		// Act
		string? assemblyName = typeof(GnmiBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(GNMI_OWNER, assemblyName);
		Assert.Equal(GnmiBuilderExtensions.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that the verb records the protocol as added on the management-capability seam of the builder's domain, selects no session protocol, and reports nothing, also when it is called twice.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseGnmiProtocol_RecordsAddedForTheDomain_AndSelectsNoSessionProtocol(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: domain);

		// Act
		INetTillerBuilder returned = builder.UseGnmiProtocol().UseGnmiProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([new FeatureRecord(FeatureSeams.MANAGEMENT_CAPABILITY, KEY, FeatureAction.Added, FeatureScope.Domain, domain, GNMI_OWNER)], History(provider));
		Assert.Empty(Findings(provider));
		Assert.Empty(domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain));
	}

	/// <summary>
	/// Verifies the descriptor. Its values are the design of the package: the gNMI specification assigns no port, and 9339 is the common choice.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseGnmiProtocol_RegistersTheGnmiDescriptor(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: domain).UseGnmiProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceEndpointDescriptor descriptor = Assert.Single(Registry(provider, domain).Descriptors);

		// Assert
		Assert.Equal(KEY, descriptor.Key);
		Assert.Equal(9339, descriptor.DefaultPort);
		Assert.Equal(EndpointCarrier.Own, descriptor.Carrier);
		Assert.Equal(EndpointNetworkTransport.Tcp, descriptor.NetworkTransport);
		Assert.Equal(KEY, descriptor.LeaseGroup);
		Assert.Equal(1, descriptor.DefaultCapacity);
		Assert.Equal(KEY, descriptor.TelemetryName);
		Assert.Equal(TransportSecretKinds.Password | TransportSecretKinds.Token | TransportSecretKinds.ClientCertificate, descriptor.AcceptedSecrets);
		Assert.False(descriptor.PayloadRedaction);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing builder.
	/// </summary>
	[Fact]
	public void UseGnmiProtocol_WithoutABuilder_Throws() =>
		Assert.Throws<ArgumentNullException>("builder", static () => GnmiBuilderExtensions.UseGnmiProtocol(null!));
}
