// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// Tests of the verb of the SNMP package: it adds the <c>snmp</c> endpoint protocol beside the session protocol of the credential domain and records itself in the feature log under the name of the assembly.
/// </summary>
public sealed class SnmpProtocolVerbTests
{
	private const string SNMP_OWNER = "GoldBull.NetTiller.Protocol.Snmp";

	private const string KEY = "snmp";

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
		string? assemblyName = typeof(SnmpBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(SNMP_OWNER, assemblyName);
		Assert.Equal(SnmpBuilderExtensions.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that the verb records the protocol as added on the management-capability seam of the builder's domain, selects no session protocol, and reports nothing, also when it is called twice.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseSnmpProtocol_RecordsAddedForTheDomain_AndSelectsNoSessionProtocol(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: domain);

		// Act
		INetTillerBuilder returned = builder.UseSnmpProtocol().UseSnmpProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([new FeatureRecord(FeatureSeams.MANAGEMENT_CAPABILITY, KEY, FeatureAction.Added, FeatureScope.Domain, domain, SNMP_OWNER)], History(provider));
		Assert.Empty(Findings(provider));
		Assert.Empty(domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain));
	}

	/// <summary>
	/// Verifies the descriptor: UDP port 161 is the SNMP agent port (RFC 3417 section 3), the rest is the design of the package. Payload redaction stays off until the package has payloads to redact.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseSnmpProtocol_RegistersTheSnmpDescriptor(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: domain).UseSnmpProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceEndpointDescriptor descriptor = Assert.Single(Registry(provider, domain).Descriptors);

		// Assert
		Assert.Equal(KEY, descriptor.Key);
		Assert.Equal(161, descriptor.DefaultPort);
		Assert.Equal(EndpointCarrier.Own, descriptor.Carrier);
		Assert.Equal(EndpointNetworkTransport.Udp, descriptor.NetworkTransport);
		Assert.True(descriptor.GuardEveryOperation);
		Assert.Equal(KEY, descriptor.LeaseGroup);
		Assert.Equal(4, descriptor.DefaultCapacity);
		Assert.Equal(KEY, descriptor.TelemetryName);
		Assert.Equal(TransportSecretKinds.Password, descriptor.AcceptedSecrets);
		Assert.False(descriptor.PayloadRedaction);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing builder.
	/// </summary>
	[Fact]
	public void UseSnmpProtocol_WithoutABuilder_Throws() =>
		Assert.Throws<ArgumentNullException>("builder", static () => SnmpBuilderExtensions.UseSnmpProtocol(null!));
}
