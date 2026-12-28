// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the verbs of the NETCONF package: they add the <c>netconf-tls</c> endpoint protocol beside the session protocol of the credential domain, register the options and their validator, and record themselves in the
/// feature log under the name of the assembly.
/// </summary>
public sealed class NetConfProtocolVerbTests
{
	private const string NETCONF_OWNER = "GoldBull.NetTiller.Protocol.NetConf";

	private const string HOST_OWNER = "Acme.Host";

	private const string KEY = "netconf-tls";

	private const string LAB = "lab";

	private static List<FeatureRecord> History(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().History.Where(static record => record.Seam == FeatureSeams.MANAGEMENT_CAPABILITY && record.Key == KEY)];

	private static List<FeatureFinding> Findings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.MANAGEMENT_CAPABILITY)];

	private static FeatureRecord Record(FeatureAction action, string owner, string? domain = null) =>
		new(FeatureSeams.MANAGEMENT_CAPABILITY, KEY, action, FeatureScope.Domain, domain, owner);

	private static IDeviceEndpointRegistry Registry(ServiceProvider provider, string? domain) =>
		domain is null ? provider.GetRequiredService<IDeviceEndpointRegistry>() : provider.GetRequiredKeyedService<IDeviceEndpointRegistry>(domain);

	private static NetConfOptions OptionsOf(ServiceProvider provider, string? domain) =>
		provider.GetRequiredService<IOptionsMonitor<NetConfOptions>>().Get(domain ?? Options.DefaultName);

	/// <summary>
	/// Verifies that the owner the verbs record is the full name of the assembly that defines them.
	/// </summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssemblyThatDefinesTheVerbs()
	{
		// Act
		string? assemblyName = typeof(NetConfBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(NETCONF_OWNER, assemblyName);
		Assert.Equal(NetConfBuilderExtensions.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that the verb records the protocol as added on the management-capability seam of the builder's domain, selects no session protocol, and reports nothing.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseNetConfProtocol_RecordsAddedForTheDomain_AndSelectsNoSessionProtocol(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);
		INetTillerBuilder returned = builder.UseNetConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([Record(FeatureAction.Added, NETCONF_OWNER, domain)], History(provider));
		Assert.Empty(Findings(provider));
		Assert.Empty(domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain));
	}

	/// <summary>
	/// Verifies the descriptor: port 6513 and mutual authentication with a client certificate from RFC 7589, the rest from the design of the package. Payload redaction stays off until the package redacts its typed payloads.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseNetConfProtocol_RegistersTheDescriptorOfNetConfOverTls(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseNetConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		DeviceEndpointDescriptor descriptor = Assert.Single(Registry(provider, domain).Descriptors);
		Assert.Equal(KEY, descriptor.Key);
		Assert.Equal("netconf", descriptor.TelemetryName);
		Assert.Equal(6513, descriptor.DefaultPort);
		Assert.Equal(EndpointCarrier.Own, descriptor.Carrier);
		Assert.Null(descriptor.CarrierService);
		Assert.Equal(EndpointNetworkTransport.Tcp, descriptor.NetworkTransport);
		Assert.False(descriptor.RequiresUsername);
		Assert.Equal(TransportSecretKinds.ClientCertificate, descriptor.AcceptedSecrets);
		Assert.Null(descriptor.LeaseGroup);
		Assert.Equal(1, descriptor.DefaultCapacity);
		Assert.False(descriptor.GuardEveryOperation);
		Assert.True(descriptor.SupportsDeviceDetection);
		Assert.False(descriptor.PayloadRedaction);
		Assert.Equal(["netconf.kill-session", "netconf.delete-config", "netconf.discard-changes", "netconf.copy-config"], descriptor.DangerousOperations);
	}

	/// <summary>
	/// Verifies that a repeat of the verb adds nothing, runs both option delegates in the order of the calls and reports nothing.
	/// </summary>
	[Fact]
	public void UseNetConfProtocol_Twice_AddsOnce_AndRunsBothDelegatesInOrder()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		List<string> order = [];

		// Act
		_ = builder.UseNetConfProtocol(_ => order.Add("first"));
		_ = builder.UseNetConfProtocol(_ => order.Add("second"));
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = OptionsOf(provider, null);

		// Assert
		Assert.Equal(["first", "second"], order);
		_ = Assert.Single(Registry(provider, null).Descriptors);
		_ = Assert.Single(provider.GetServices<IValidateOptions<NetConfOptions>>());
		Assert.Equal([Record(FeatureAction.Added, NETCONF_OWNER)], History(provider));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies that the key added by another owner, before or after the package, is a problem of the feature log.
	/// </summary>
	/// <param name="hostFirst">Whether the host adds the key before the verb runs.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseNetConfProtocol_WithTheKeyOfAnotherOwner_IsAProblem(bool hostFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		DeviceEndpointDescriptor other = new() { Key = KEY, DefaultPort = 8443 };

		// Act
		if (hostFirst)
		{
			_ = builder.AddEndpointProtocol(HOST_OWNER, other).UseNetConfProtocol();
		}
		else
		{
			_ = builder.UseNetConfProtocol().AddEndpointProtocol(HOST_OWNER, other);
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
	public void UseNetConfProtocol_WithASection_BindsTheOptions()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["NetTiller:NetConf:RequestTimeout"] = "00:00:45",
			["NetTiller:NetConf:HelloTimeout"] = "00:00:05",
			["NetTiller:NetConf:MaxMessageBytes"] = "1024",
			["NetTiller:NetConf:SessionIdleTimeout"] = "00:02:00",
		}).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseNetConfProtocol("NetTiller:NetConf");
		using ServiceProvider provider = services.BuildServiceProvider();
		NetConfOptions options = OptionsOf(provider, null);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(45), options.RequestTimeout);
		Assert.Equal(TimeSpan.FromSeconds(5), options.HelloTimeout);
		Assert.Equal(1024, options.MaxMessageBytes);
		Assert.Equal(TimeSpan.FromMinutes(2), options.SessionIdleTimeout);
	}

	/// <summary>
	/// Verifies that the options of a domain are validated when they are read.
	/// </summary>
	[Fact]
	public void UseNetConfProtocol_WithInvalidOptions_FailsWhenTheyAreRead()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseNetConfProtocol(options => options.MaxMessageBytes = 0);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider, LAB));
	}

	/// <summary>
	/// Verifies that the update verb changes the options of a domain that has the protocol and is recorded as an update.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UpdateNetConfProtocol_AfterUse_ChangesTheOptions(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseNetConfProtocol().UpdateNetConfProtocol(options => options.MaxMessageBytes = 4096);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(4096, OptionsOf(provider, domain).MaxMessageBytes);
		Assert.Equal([Record(FeatureAction.Added, NETCONF_OWNER, domain), Record(FeatureAction.Updated, NETCONF_OWNER, domain)], History(provider));
		Assert.Empty(Findings(provider));
	}

	/// <summary>
	/// Verifies that an update of a domain without the protocol is a problem and does not run the delegate.
	/// </summary>
	[Fact]
	public void UpdateNetConfProtocol_WithoutUse_IsAProblem_AndDoesNotRun()
	{
		// Arrange
		ServiceCollection services = new();
		bool ran = false;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UpdateNetConfProtocol(_ => ran = true);
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = OptionsOf(provider, null);

		// Assert
		Assert.False(ran);
		Assert.Equal(FeatureSeverity.Problem, Assert.Single(Findings(provider)).Severity);
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing builder, delegate or section name.
	/// </summary>
	[Fact]
	public void TheNetConfVerbs_RefuseBadArguments()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetConfBuilderExtensions.UseNetConfProtocol(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetConfBuilderExtensions.UseNetConfProtocol(null!, "NetTiller:NetConf"));
		_ = Assert.Throws<ArgumentNullException>(static () => NetConfBuilderExtensions.UpdateNetConfProtocol(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateNetConfProtocol(null!));
		_ = Assert.Throws<ArgumentException>(() => builder.UseNetConfProtocol(" "));
	}
}
