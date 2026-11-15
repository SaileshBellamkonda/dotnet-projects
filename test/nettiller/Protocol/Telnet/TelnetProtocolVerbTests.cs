// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Tests of the session protocol verb of the Telnet package: selecting Telnet registers its factory for the credential domain, replaces what the domain selected before, runs the option delegates in the order of the calls,
/// and records itself in the feature log under the name of the assembly that defines it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetProtocolVerbTests
{
	private const string TELNET_OWNER = "GoldBull.NetTiller.Protocol.Telnet";

	private const string HOST_OWNER = "Acme.Host";

	private const string LAB = "lab";

	private static FeatureCatalog CatalogOf(ServiceProvider provider) => provider.GetRequiredService<FeatureCatalog>();

	private static FeatureRecord Record(string key, FeatureAction action, string owner, string? domain = null) =>
		new(FeatureSeams.SESSION_PROTOCOL, key, action, FeatureScope.Domain, domain, owner);

	// The history of the verb is the history of the session-protocol seam: the verb records itself under the name of its assembly and writes no other record there, for example none for a transport name it claims. The default groups of
	// NetTiller.Core record on other seams (the detector, the file transcript sink), and the view of the verb is judged on its seam too.
	private static List<FeatureRecord> VerbHistory(ServiceProvider provider) =>
		[.. CatalogOf(provider).History.Where(static record => record.Seam == FeatureSeams.SESSION_PROTOCOL)];

	private static List<FeatureRecord> VerbEffective(ServiceProvider provider) =>
		[.. CatalogOf(provider).Effective.Where(static record => record.Seam == FeatureSeams.SESSION_PROTOCOL)];

	/// <summary>
	/// Verifies that the owner the Telnet verbs record is the full name of the assembly that defines them.
	/// </summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssemblyThatDefinesTheVerbs()
	{
		// Act
		string? assemblyName = typeof(NetTillerTelnetBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(TELNET_OWNER, assemblyName);
		Assert.Equal(NetTillerTelnetBuilderExtensions.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that selecting Telnet records the protocol name as the key, for the credential domain of the builder, as selected, under the owner of the package, and reports nothing.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_OnAFreshBuilder_RecordsSelectedForTheDomain_AndReportsNothing(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);
		INetTillerBuilder returned = builder.UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([Record("telnet", FeatureAction.Selected, TELNET_OWNER, domain)], VerbEffective(provider));
		Assert.Equal([Record("telnet", FeatureAction.Selected, TELNET_OWNER, domain)], VerbHistory(provider));
		Assert.Empty(ProtocolFindings(provider));
		Assert.Equal(["telnet"], FactoryNames(provider, domain));
	}

	/// <summary>
	/// Verifies that the verb that binds the options from a configuration section selects Telnet in the same way, and that the bound option switches Telnet on.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_WithASection_RecordsSelected_AndBindsTheOptions()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Telnet:Allow"] = "true" }).Build();
		ServiceCollection services = new();
		_ = services.AddSingleton(configuration);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol("NetTiller:Telnet");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([Record("telnet", FeatureAction.Selected, TELNET_OWNER)], VerbEffective(provider));
		Assert.True(provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.Allow);
	}

	/// <summary>
	/// Verifies that selecting Telnet twice leaves one factory registration in the domain, runs both option delegates in the order of the calls, keeps the protocol in force once, and records the repeat as a replacement that
	/// is information.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_Twice_LeavesOneFactory_RunsBothDelegatesInOrder_AndRecordsReplacedAsInformation(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);
		List<string> order = [];

		// Act
		_ = builder.UseTelnetProtocol(options =>
		{
			order.Add("first");
			options.Allow = true;
		});
		_ = builder.UseTelnetProtocol(options =>
		{
			order.Add("second");
			options.Allow = false;
		});
		using ServiceProvider provider = services.BuildServiceProvider();
		TelnetOptions resolved = provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().Get(domain);

		// Assert
		Assert.Equal(["telnet"], FactoryNames(provider, domain));
		Assert.Equal(["first", "second"], order);
		Assert.False(resolved.Allow);
		Assert.Equal([Record("telnet", FeatureAction.Replaced, TELNET_OWNER, domain)], VerbEffective(provider));
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(TELNET_OWNER, finding.Owner);
	}

	/// <summary>
	/// Verifies that selecting Telnet registers the descriptor of Telnet for the credential domain of the builder, and that it equals the descriptor that the Telnet-like test doubles are registered with, so that a double is described
	/// like the protocol it stands in for.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_RegistersTheDescriptorOfTelnet_ForTheDomainOfTheBuilder(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		TransportDescriptor descriptor = domain is null ? provider.GetRequiredService<TransportDescriptor>() : provider.GetRequiredKeyedService<TransportDescriptor>(domain);
		Assert.Equal(TransportDescriptor.ForTelnetLike(), descriptor);
		Assert.Equal("telnet", descriptor.Key);
		Assert.Equal(TelnetOptions.DEFAULT_PORT, descriptor.DefaultPort);
		Assert.False(descriptor.RequiresUsername);
		Assert.Equal(TransportSecretKinds.Password, descriptor.AcceptedSecrets);
		Assert.Equal(TransportLoginStyle.InBandDialog, descriptor.Login);
		Assert.False(descriptor.SupportsFileChannel);
		Assert.False(descriptor.SupportsShelllessConnection);
		Assert.Equal("telnet", descriptor.TelemetryName);
		Assert.True(descriptor.SkipsConfigPreflight);
		Assert.Null(domain is null ? provider.GetKeyedService<TransportDescriptor>(LAB) : provider.GetService<TransportDescriptor>());
	}

	/// <summary>
	/// Verifies that a protocol the host selected before is replaced by Telnet: its factory is removed, Telnet's is the only one, and the replacement is information that names another package.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_AfterACustomProtocol_ReplacesIt_AsInformation()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseCustomProtocol("Acme.Links", TransportDescriptor.ForCustom("acme-link"), new LinkFactory()).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["telnet"], FactoryNames(provider, null));
		Assert.Equal([Record("telnet", FeatureAction.Replaced, TELNET_OWNER)], VerbEffective(provider));
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>
	/// Verifies that the refusal of a Telnet connection that is not allowed names the verb that selects Telnet, which is the verb a host calls.
	/// </summary>
	[Fact]
	public void DisabledMessage_NamesTheVerbThatSelectsTelnet()
	{
		// Act and Assert
		Assert.Contains("UseTelnetProtocol(", TelnetTransportFactory.DISABLED_MESSAGE, StringComparison.Ordinal);
		Assert.Contains("TelnetOptions.Allow", TelnetTransportFactory.DISABLED_MESSAGE, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing builder and a blank section name.
	/// </summary>
	[Fact]
	public void TheTelnetVerbs_RefuseBadArguments()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerTelnetBuilderExtensions.UseTelnetProtocol(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerTelnetBuilderExtensions.UseTelnetProtocol(null!, "NetTiller:Telnet"));
		_ = Assert.Throws<ArgumentException>(() => builder.UseTelnetProtocol(" "));
		_ = Assert.Throws<ArgumentException>(() => builder.UseTelnetProtocol(string.Empty));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory));
	}

	/// <summary>
	/// Verifies that a host protocol with the name 'telnet' is never a problem, whichever of the host and the package selects first: the later selection replaces the earlier one and is recorded as information, it is the
	/// one in force, and the options of NetTiller stay valid.
	/// </summary>
	/// <param name="hostFirst">Whether the host selects the name before the verb runs.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseTelnetProtocol_WithAHostProtocolOfTheSameName_TheLaterSelectionWins_AsInformation_InEitherOrder(bool hostFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		if (hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST_OWNER, TransportDescriptor.ForTelnetLike(), new LinkFactory());
		}

		_ = builder.UseTelnetProtocol();
		if (!hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST_OWNER, TransportDescriptor.ForTelnetLike(), new LinkFactory());
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		IReadOnlyList<FeatureFinding> findings = ProtocolFindings(provider);
		Assert.Equal(0, findings.Count(static finding => finding.Severity == FeatureSeverity.Problem));
		Assert.Equal(1, findings.Count(static finding => finding.Severity == FeatureSeverity.Information));
		Assert.Equal(hostFirst ? TELNET_OWNER : HOST_OWNER, Assert.Single(VerbEffective(provider)).Owner);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that selecting Telnet registers one factory named telnet and no capability provider for any facility, because a Telnet connection has no channels or files to offer.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_RegistersTheTelnetFactory_AndNoCapabilityProvider()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(CapabilityTypesRegistered(services));
		Assert.Equal(["telnet"], FactoryNames(provider, null));
	}

	/// <summary>
	/// Verifies that selecting Telnet twice registers one factory and applies the configuration of the second call.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_CalledTwice_RegistersOneFactory_AndAppliesTheConfigurationOfTheSecondCall()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseTelnetProtocol().UseTelnetProtocol(static options => options.Allow = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		Assert.Equal("telnet", factory.Name);
		Assert.True(provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue.Allow);
	}

	/// <summary>
	/// Verifies that selecting Telnet for the default domain and for a keyed domain registers a factory for each: one unkeyed, and one under the service key of the keyed domain.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_ForTwoCredentialDomains_RegistersAFactoryForEach()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		_ = services.AddNetTiller(serviceKey: LAB).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		Assert.NotNull(provider.GetKeyedService<IDeviceTransportFactory>(LAB));
	}

	/// <summary>
	/// Verifies that a container that selected Telnet lists no capability provider of the SSH package, neither for the channels nor for the file transfer.
	/// </summary>
	[Fact]
	public void TheContainer_ListsNoCapabilityProviderOfTelnet()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
		Assert.Empty(provider.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>());
	}

	/// <summary>
	/// Verifies that selecting Telnet registers the factory named telnet in the default domain and, for a builder with a service key, under that key only.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_RegistersTheTelnetFactory_InTheDefaultDomain_AndInAKeyedDomain()
	{
		// Arrange
		ServiceCollection defaultDomain = new();
		ServiceCollection keyedDomain = new();

		// Act
		_ = defaultDomain.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		_ = keyedDomain.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseTelnetProtocol();

		// Assert
		Assert.Equal(["telnet"], FactoryNamesOf(defaultDomain, null));
		Assert.Equal(["telnet"], FactoryNamesOf(keyedDomain, LAB));
		Assert.Empty(FactoryNamesOf(keyedDomain, null));
	}

	/// <summary>
	/// Verifies that selecting Telnet a second time for the same domain changes no registration: the number of services and the factory are those of the first call.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_Twice_ChangesNoRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.UseTelnetProtocol();
		int registered = services.Count;
		string[] factories = FactoryNamesOf(services, null);

		// Act
		_ = builder.UseTelnetProtocol();

		// Assert
		Assert.Equal(registered, services.Count);
		Assert.Equal(factories, FactoryNamesOf(services, null));
	}

	/// <summary>
	/// Verifies that selecting Telnet for a second domain registers keyed services under the key of that domain only, and registers nothing a second time that every domain shares, an unkeyed transport factory included.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_ForASecondDomain_RegistersOnlyKeyedServicesOfThatDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: LAB);
		HashSet<ServiceDescriptor> known = new(services, ReferenceEqualityComparer.Instance);

		// Act
		_ = keyed.UseTelnetProtocol();
		List<ServiceDescriptor> added = [.. services.Where(descriptor => !known.Contains(descriptor))];

		// Assert
		Assert.Contains(added, static descriptor => descriptor.IsKeyedService);
		foreach (ServiceDescriptor descriptor in added)
		{
			if (descriptor.IsKeyedService)
			{
				Assert.Equal(LAB, descriptor.ServiceKey);
				continue;
			}

			Assert.NotEqual(typeof(IDeviceTransportFactory), descriptor.ServiceType);
			Assert.DoesNotContain(known, other => !other.IsKeyedService && IsTheSameRegistration(other, descriptor));
		}
	}

	/// <summary>
	/// Verifies that selecting Telnet for the default domain and for a keyed domain leaves the options of NetTiller and the options of Telnet valid in both.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_InTwoDomains_LeavesTheOptionsValidInBoth()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol();
		_ = services.AddNetTiller(serviceKey: LAB).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Exception? failure = Xunit.Record.Exception(() =>
		{
			_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			_ = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(LAB);
			_ = provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().CurrentValue;
			_ = provider.GetRequiredService<IOptionsMonitor<TelnetOptions>>().Get(LAB);
		});

		// Assert
		Assert.Null(failure);
		Assert.Empty(ProtocolFindings(provider));
	}

	private sealed class LinkFactory : IDeviceTransportFactory
	{
		public string Name => "acme-link";

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
