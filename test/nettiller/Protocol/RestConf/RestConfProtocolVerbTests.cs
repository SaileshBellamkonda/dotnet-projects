// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the verbs of the RESTCONF package: they add the <c>restconf</c> endpoint protocol beside the session protocol of the credential domain, register the options and their validator, and record themselves in the
/// feature log under the name of the assembly.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfProtocolVerbTests
{
	private const string RESTCONF_OWNER = "GoldBull.NetTiller.Protocol.RestConf";

	private const string HOST_OWNER = "Acme.Host";

	private const string LAB = "lab";

	private static List<FeatureRecord> History(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().History.Where(static record => record.Seam == FeatureSeams.MANAGEMENT_CAPABILITY && record.Key == "restconf")];

	private static List<FeatureFinding> Findings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.MANAGEMENT_CAPABILITY)];

	private static FeatureRecord Record(FeatureAction action, string owner, string? domain = null) =>
		new(FeatureSeams.MANAGEMENT_CAPABILITY, "restconf", action, FeatureScope.Domain, domain, owner);

	private static IDeviceEndpointRegistry Registry(ServiceProvider provider, string? domain) =>
		domain is null ? provider.GetRequiredService<IDeviceEndpointRegistry>() : provider.GetRequiredKeyedService<IDeviceEndpointRegistry>(domain);

	private static RestConfOptions OptionsOf(ServiceProvider provider, string? domain) =>
		provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().Get(domain ?? Options.DefaultName);

	/// <summary>
	/// Verifies that the owner the verbs record is the full name of the assembly that defines them.
	/// </summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssemblyThatDefinesTheVerbs()
	{
		// Act
		string? assemblyName = typeof(RestConfBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(RESTCONF_OWNER, assemblyName);
		Assert.Equal(RestConfBuilderExtensions.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that the verb records the protocol as added on the management-capability seam of the builder's domain, selects no session protocol, and reports nothing.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseRestConfProtocol_RecordsAddedForTheDomain_AndSelectsNoSessionProtocol(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);
		INetTillerBuilder returned = builder.UseRestConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([Record(FeatureAction.Added, RESTCONF_OWNER, domain)], History(provider));
		Assert.Empty(Findings(provider));
		Assert.Empty(domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain));
	}

	/// <summary>
	/// Verifies the descriptor: port 443 and TLS over TCP from RFC 8040 section 2, the rest from the design of the package. Payload redaction stays off until the package redacts its typed payloads.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseRestConfProtocol_RegistersTheDescriptorOfRestConf(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseRestConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		DeviceEndpointDescriptor descriptor = Assert.Single(Registry(provider, domain).Descriptors);
		Assert.Equal("restconf", descriptor.Key);
		Assert.Equal(443, descriptor.DefaultPort);
		Assert.Equal(EndpointCarrier.Own, descriptor.Carrier);
		Assert.Equal(EndpointNetworkTransport.Tcp, descriptor.NetworkTransport);
		Assert.True(descriptor.GuardEveryOperation);
		Assert.Null(descriptor.LeaseGroup);
		Assert.Equal(4, descriptor.DefaultCapacity);
		Assert.False(descriptor.RequiresUsername);
		Assert.Equal(TransportSecretKinds.Token | TransportSecretKinds.ClientCertificate | TransportSecretKinds.Password, descriptor.AcceptedSecrets);
		Assert.False(descriptor.PayloadRedaction);
		Assert.True(descriptor.SupportsDeviceDetection);
	}

	/// <summary>
	/// Verifies that a repeat of the verb adds nothing, runs both option delegates in the order of the calls and reports nothing.
	/// </summary>
	[Fact]
	public void UseRestConfProtocol_Twice_AddsOnce_AndRunsBothDelegatesInOrder()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		List<string> order = [];

		// Act
		_ = builder.UseRestConfProtocol(_ => order.Add("first"));
		_ = builder.UseRestConfProtocol(_ => order.Add("second"));
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = OptionsOf(provider, null);

		// Assert
		Assert.Equal(["first", "second"], order);
		_ = Assert.Single(Registry(provider, null).Descriptors);
		Assert.Equal([Record(FeatureAction.Added, RESTCONF_OWNER)], History(provider));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies that the key added by another owner, before or after the package, is a problem of the feature log.
	/// </summary>
	/// <param name="hostFirst">Whether the host adds the key before the verb runs.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseRestConfProtocol_WithTheKeyOfAnotherOwner_IsAProblem(bool hostFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		DeviceEndpointDescriptor other = new() { Key = "restconf", DefaultPort = 8443 };

		// Act
		if (hostFirst)
		{
			_ = builder.AddEndpointProtocol(HOST_OWNER, other).UseRestConfProtocol();
		}
		else
		{
			_ = builder.UseRestConfProtocol().AddEndpointProtocol(HOST_OWNER, other);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(Findings(provider));
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
	}

	/// <summary>
	/// Verifies that the verb that takes a configuration section binds every option of the domain from it.
	/// </summary>
	[Fact]
	public void UseRestConfProtocol_WithASection_BindsTheOptions()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["NetTiller:RestConf:RootPath"] = "/api/restconf",
			["NetTiller:RestConf:RequestTimeout"] = "00:00:45",
			["NetTiller:RestConf:MaxResponseBytes"] = "1024",
			["NetTiller:RestConf:PreferredEncoding"] = "Xml",
		}).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseRestConfProtocol("NetTiller:RestConf");
		using ServiceProvider provider = services.BuildServiceProvider();
		RestConfOptions options = OptionsOf(provider, null);

		// Assert
		Assert.Equal("/api/restconf", options.RootPath);
		Assert.Equal(TimeSpan.FromSeconds(45), options.RequestTimeout);
		Assert.Equal(1024, options.MaxResponseBytes);
		Assert.Equal(RestConfEncoding.Xml, options.PreferredEncoding);
	}

	/// <summary>
	/// Verifies that the update verb changes the options of a domain that has the protocol and is recorded as an update.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UpdateRestConfProtocol_AfterUse_ChangesTheOptions(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseRestConfProtocol().UpdateRestConfProtocol(options => options.RootPath = "/r");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("/r", OptionsOf(provider, domain).RootPath);
		Assert.Equal([Record(FeatureAction.Added, RESTCONF_OWNER, domain), Record(FeatureAction.Updated, RESTCONF_OWNER, domain)], History(provider));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies that an update of a domain without the protocol is a problem and does not run the delegate.
	/// </summary>
	[Fact]
	public void UpdateRestConfProtocol_WithoutUse_IsAProblem_AndDoesNotRun()
	{
		// Arrange
		ServiceCollection services = new();
		bool ran = false;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UpdateRestConfProtocol(_ => ran = true);
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = OptionsOf(provider, null);

		// Assert
		Assert.False(ran);
		Assert.Equal(FeatureSeverity.Problem, Assert.Single(Findings(provider)).Severity);
	}

	/// <summary>
	/// Verifies that a pool capacity below one, which a host sets through the Core verb, is refused as a problem and leaves the descriptor as it was.
	/// </summary>
	[Fact]
	public void UpdateEndpointProtocol_WithANegativeCapacity_IsAProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseRestConfProtocol().UpdateEndpointProtocol(HOST_OWNER, "restconf", options => options.DefaultCapacity = -1);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(FeatureSeverity.Problem, Assert.Single(Findings(provider)).Severity);
		Assert.Equal(4, Assert.Single(Registry(provider, null).Descriptors).DefaultCapacity);
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing builder, delegate or section name.
	/// </summary>
	[Fact]
	public void TheRestConfVerbs_RefuseBadArguments()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => RestConfBuilderExtensions.UseRestConfProtocol(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => RestConfBuilderExtensions.UseRestConfProtocol(null!, "NetTiller:RestConf"));
		_ = Assert.Throws<ArgumentNullException>(static () => RestConfBuilderExtensions.UpdateRestConfProtocol(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateRestConfProtocol(null!));
		_ = Assert.Throws<ArgumentException>(() => builder.UseRestConfProtocol(" "));
	}
}
