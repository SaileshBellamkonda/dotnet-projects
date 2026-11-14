// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Telnet;

using Microsoft.Extensions.Configuration;

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the session protocol verbs of the SSH package and what they do beside the verbs of the Telnet package: the protocol is exclusive in a credential domain, a second selection replaces the first with what it
/// owned, the domains select independently, the options of the active protocol are updated in place, and every verb records itself in the feature log under the name of the assembly that defines it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshProtocolVerbTests
{
	private const string SSH_OWNER = "GoldBull.NetTiller.Protocol.Ssh";

	private const string TELNET_OWNER = "GoldBull.NetTiller.Protocol.Telnet";

	private const string HOST_OWNER = "Acme.Host";

	private const string LAB = "lab";

	private static FeatureCatalog CatalogOf(ServiceProvider provider) => provider.GetRequiredService<FeatureCatalog>();

	private static FeatureRecord Record(string key, FeatureAction action, string owner, string? domain = null) =>
		new(FeatureSeams.SESSION_PROTOCOL, key, action, FeatureScope.Domain, domain, owner);

	// The records of the session-protocol seam that are in force. The SSH verb also adds its capability providers, which the capability-provider seam records; those are looked at by the tests of that seam.
	private static List<FeatureRecord> ProtocolRecords(ServiceProvider provider) =>
		[.. CatalogOf(provider).Effective.Where(static record => record.Seam == FeatureSeams.SESSION_PROTOCOL)];

	// The history of the session-protocol seam: the verbs record themselves under the name of their assembly and write no other record on it, for example none for a transport name they claim.
	private static List<FeatureRecord> VerbHistory(ServiceProvider provider) =>
		[.. CatalogOf(provider).History.Where(static record => record.Seam == FeatureSeams.SESSION_PROTOCOL)];

	private static Type[] ByName(IEnumerable<Type> types) => [.. types.OrderBy(static type => type.FullName, StringComparer.Ordinal)];

	#region Recording

	/// <summary>
	/// Verifies that the owner the SSH verbs record is the full name of the assembly that defines them.
	/// </summary>
	[Fact]
	public void Owner_IsTheFullNameOfTheAssemblyThatDefinesTheVerbs()
	{
		// Act
		string? assemblyName = typeof(NetTillerSshBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(SSH_OWNER, assemblyName);
		Assert.Equal(NetTillerSshBuilderExtensions.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that selecting SSH adds the two capability providers of the package to the whole container, records them on the capability-provider seam under the owner of Core, which defines the verb that adds them, and that a keyed
	/// builder is told, as information, that they apply to every domain.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_RecordsTheCapabilityProvidersForTheWholeContainer(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		List<FeatureRecord> providers = [.. CatalogOf(provider).Effective.Where(static record => record.Seam == FeatureSeams.CAPABILITY_PROVIDER)];
		Assert.Equal(["IFileTransferProvider.ScpCapabilityProvider", "ISshChannelProvider.SshChannelCapabilityProvider"], [.. providers.Select(static record => record.Key).Order(StringComparer.Ordinal)]);
		Assert.All(providers, static record => Assert.Equal(FeatureScope.Container, record.Scope));
		Assert.All(providers, static record => Assert.Equal("GoldBull.NetTiller.Core", record.Owner));
		Assert.DoesNotContain(CatalogOf(provider).Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal(keyed ? 2 : 0, CatalogOf(provider).Findings.Count(static finding => finding.Seam == FeatureSeams.CAPABILITY_PROVIDER && finding.Severity == FeatureSeverity.Information));
	}

	/// <summary>
	/// Verifies that selecting SSH records the protocol name as the key, for the credential domain of the builder, as selected, under the owner of the package, and reports nothing.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_OnAFreshBuilder_RecordsSelectedForTheDomain_AndReportsNothing(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);
		INetTillerBuilder returned = builder.UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER, domain)], ProtocolRecords(provider));
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER, domain)], VerbHistory(provider));
		Assert.Empty(ProtocolFindings(provider));
		Assert.Equal(["ssh"], FactoryNames(provider, domain));
	}

	/// <summary>
	/// Verifies that the verb that binds the options from a configuration section selects SSH in the same way.
	/// </summary>
	[Fact]
	public void UseSshProtocol_WithASection_RecordsSelected_AndRegistersTheFactory()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: false);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER)], ProtocolRecords(provider));
		Assert.Equal(["ssh"], FactoryNames(provider, null));
		Assert.IsType<SshTransportFactory>(Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
	}

	/// <summary>
	/// Verifies that a null argument binds to the overload with the options delegate and selects SSH, so the call compiles and is not ambiguous with the overload that takes a section name.
	/// </summary>
	[Fact]
	public void UseSshProtocol_WithANullArgument_IsNotAmbiguous_AndSelectsSsh()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(null);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER)], ProtocolRecords(provider));
	}

	#endregion

	#region Exclusive per credential domain

	/// <summary>
	/// Verifies that selecting SSH twice leaves one factory registration in the domain, runs both option delegates in the order of the calls, keeps the protocol in force once, and records the repeat as a replacement that
	/// is information.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_Twice_LeavesOneFactory_RunsBothDelegatesInOrder_AndRecordsReplacedAsInformation(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);
		List<string> order = [];

		// Act
		_ = builder.UseSshProtocol(options =>
		{
			order.Add("first");
			options.MaxConcurrentChannels = 5;
		});
		_ = builder.UseSshProtocol(options =>
		{
			order.Add("second");
			options.KeepAliveInterval = TimeSpan.FromSeconds(3);
		});
		using ServiceProvider provider = services.BuildServiceProvider();
		SshOptions resolved = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().Get(domain);

		// Assert
		Assert.Equal(["ssh"], FactoryNames(provider, domain));
		Assert.Equal(["first", "second"], order);
		Assert.Equal(5, resolved.MaxConcurrentChannels);
		Assert.Equal(TimeSpan.FromSeconds(3), resolved.KeepAliveInterval);
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
		Assert.Equal([Record("ssh", FeatureAction.Replaced, SSH_OWNER, domain)], ProtocolRecords(provider));
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(SSH_OWNER, finding.Owner);
	}

	/// <summary>
	/// Verifies that selecting Telnet and then SSH leaves SSH only: Telnet's factory is gone, SSH is the only protocol in force, the history keeps both selections, and the replacement is information that names another package.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_ThenUseSshProtocol_LeavesSshOnly()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseTelnetProtocol().UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["ssh"], FactoryNames(provider, null));
		Assert.Equal([Record("ssh", FeatureAction.Replaced, SSH_OWNER)], ProtocolRecords(provider));
		Assert.Equal([Record("telnet", FeatureAction.Selected, TELNET_OWNER), Record("ssh", FeatureAction.Replaced, SSH_OWNER)], VerbHistory(provider));
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal("ssh", finding.Key);
		Assert.Equal(SSH_OWNER, finding.Owner);
		Assert.DoesNotContain(ProtocolFindings(provider), static item => item.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that selecting SSH and then Telnet leaves Telnet only, in the same way.
	/// </summary>
	[Fact]
	public void UseSshProtocol_ThenUseTelnetProtocol_LeavesTelnetOnly()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol().UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["telnet"], FactoryNames(provider, null));
		Assert.Equal([Record("telnet", FeatureAction.Replaced, TELNET_OWNER)], ProtocolRecords(provider));
		Assert.Equal(FeatureSeverity.Information, Assert.Single(ProtocolFindings(provider)).Severity);
	}

	/// <summary>
	/// Verifies that SSH selected again after Telnet replaced it registers the SSH factory again: the selection owns its factory.
	/// </summary>
	[Fact]
	public void UseSshProtocol_AfterTelnetReplacedIt_RegistersTheSshFactoryAgain()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol().UseTelnetProtocol().UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["ssh"], FactoryNames(provider, null));
		Assert.IsType<SshTransportFactory>(Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
		Assert.Equal([Record("ssh", FeatureAction.Replaced, SSH_OWNER)], ProtocolRecords(provider));
		Assert.DoesNotContain(ProtocolFindings(provider), static item => item.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that the capability providers of SSH and the validator of its options stay in the container when Telnet replaces SSH, as the container shares them and they answer for SSH connections only.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_AfterSsh_KeepsTheContainerWideRegistrationsOfSsh()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol().UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>());
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>());
		Assert.Contains(provider.GetServices<IValidateOptions<SshOptions>>(), static validator => validator is SshOptionsValidator);
	}

	/// <summary>
	/// Verifies that a mixed fleet is two credential domains: SSH in one, Telnet in the other, and each domain keeps its own factory, its own protocol in force and its own record.
	/// </summary>
	[Fact]
	public void AMixedFleet_IsTwoKeyedDomains_EachWithItsOwnProtocol()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "routers").UseSshProtocol();
		_ = services.AddNetTiller(serviceKey: "legacy").UseTelnetProtocol(static options => options.Allow = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["ssh"], FactoryNames(provider, "routers"));
		Assert.Equal(["telnet"], FactoryNames(provider, "legacy"));
		Assert.Empty(provider.GetServices<IDeviceTransportFactory>());
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER, "routers"), Record("telnet", FeatureAction.Selected, TELNET_OWNER, "legacy")], ProtocolRecords(provider));
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that selecting Telnet in one credential domain does not remove SSH from another, in either order.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_InOneDomain_LeavesTheSshOfAnotherDomainAlone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol();

		// Act
		_ = services.AddNetTiller(serviceKey: LAB).UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["ssh"], FactoryNames(provider, null));
		Assert.Equal(["telnet"], FactoryNames(provider, LAB));
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER), Record("telnet", FeatureAction.Replaced, TELNET_OWNER, LAB)], ProtocolRecords(provider));
	}

	/// <summary>
	/// Verifies that selecting SSH registers the descriptor of SSH for the credential domain of the builder, and that it equals the descriptor that the SSH-like test doubles are registered with, so that a double is described like the
	/// protocol it stands in for.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_RegistersTheDescriptorOfSsh_ForTheDomainOfTheBuilder(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		TransportDescriptor descriptor = domain is null ? provider.GetRequiredService<TransportDescriptor>() : provider.GetRequiredKeyedService<TransportDescriptor>(domain);
		Assert.Equal(TransportDescriptor.ForSshLike(), descriptor);
		Assert.Equal("ssh", descriptor.Key);
		Assert.Equal(SshOptions.DEFAULT_PORT, descriptor.DefaultPort);
		Assert.True(descriptor.RequiresUsername);
		Assert.Equal(TransportSecretKinds.Password | TransportSecretKinds.PrivateKey, descriptor.AcceptedSecrets);
		Assert.Equal(TransportLoginStyle.TransportAuthenticated, descriptor.Login);
		Assert.True(descriptor.SupportsFileChannel);
		Assert.True(descriptor.SupportsShelllessConnection);
		Assert.Equal("ssh", descriptor.TelemetryName);
		Assert.False(descriptor.SkipsConfigPreflight);
		Assert.Null(domain is null ? provider.GetKeyedService<TransportDescriptor>(LAB) : provider.GetService<TransportDescriptor>());
	}

	/// <summary>
	/// Verifies that selecting SSH again leaves one descriptor, and that selecting Telnet in the same domain replaces the descriptor of SSH, in the default domain and in a keyed one, while the other domain keeps its own.
	/// </summary>
	[Fact]
	public void UseTelnetProtocol_AfterUseSshProtocol_ReplacesTheDescriptor_OfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol().UseSshProtocol().UseTelnetProtocol();
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(TransportDescriptor.ForTelnetLike(), Assert.Single(provider.GetServices<TransportDescriptor>()));
		Assert.Equal(TransportDescriptor.ForSshLike(), Assert.Single(provider.GetKeyedServices<TransportDescriptor>(LAB)));
	}

	/// <summary>
	/// Verifies that the host replaces the SSH transport with a test double of its own, with the verb that selects a custom protocol, after the verb of the package: the double is the only factory, named ssh, and the
	/// replacement is information, not a problem.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_AfterUseSshProtocol_ReplacesTheSshFactoryWithTheTestDouble()
	{
		// Arrange
		ServiceCollection services = new();
		DoubleFactory fake = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol().UseCustomProtocol("Acme.Tests", TransportDescriptor.ForSshLike(), fake);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		Assert.Equal("ssh", factory.Name);
		Assert.IsNotType<SshTransportFactory>(factory);
		Assert.Equal([Record("ssh", FeatureAction.Replaced, "Acme.Tests")], ProtocolRecords(provider));
		Assert.DoesNotContain(ProtocolFindings(provider), static item => item.Severity == FeatureSeverity.Problem);
		Assert.Single(ProtocolFindings(provider));
	}

	#endregion

	#region Registrations

	/// <summary>
	/// Verifies that selecting SSH registers one factory named ssh and capability providers for exactly two facilities, the SSH channel provider and the SCP file transfer provider, and for no other.
	/// </summary>
	[Fact]
	public void UseSshProtocol_RegistersTheSshFactory_AndProvidersForExactlyTheChannelAndFileTransferFacilities()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(ByName([typeof(ISshChannelProvider), typeof(IFileTransferProvider)]), ByName(CapabilityTypesRegistered(services)));
		Assert.Equal(["ssh"], FactoryNames(provider, null));
	}

	/// <summary>
	/// Verifies that selecting SSH for the default domain and for a keyed domain registers a factory for each: one unkeyed, and one under the service key of the keyed domain.
	/// </summary>
	[Fact]
	public void UseSshProtocol_ForTwoCredentialDomains_RegistersAFactoryForEach()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		Assert.NotNull(provider.GetKeyedService<IDeviceTransportFactory>(LAB));
	}

	/// <summary>
	/// Verifies that the capability providers of the container are those of SSH, one for each facility, also when Telnet is selected as well, and that no provider answers for another facility.
	/// </summary>
	[Fact]
	public void TheContainer_ListsTheCapabilityProvidersOfSsh_AlsoWithTelnetSelected()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseSshProtocol();
		_ = builder.UseTelnetProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.IsType<SshChannelCapabilityProvider>(Assert.Single(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>()));
		_ = Assert.IsType<ScpCapabilityProvider>(Assert.Single(provider.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>()));
		Assert.Empty(provider.GetServices<IDeviceCapabilityProvider<Uri>>());
	}

	/// <summary>
	/// Verifies that selecting SSH registers the factory named ssh in the default domain and, for a builder with a service key, under that key only.
	/// </summary>
	[Fact]
	public void UseSshProtocol_RegistersTheSshFactory_InTheDefaultDomain_AndInAKeyedDomain()
	{
		// Arrange
		ServiceCollection defaultDomain = new();
		ServiceCollection keyedDomain = new();

		// Act
		_ = defaultDomain.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		_ = keyedDomain.AddNetTillerWithDefaultDrivers(serviceKey: LAB).UseSshProtocol();

		// Assert
		Assert.Equal(["ssh"], FactoryNamesOf(defaultDomain, null));
		Assert.Equal(["ssh"], FactoryNamesOf(keyedDomain, LAB));
		Assert.Empty(FactoryNamesOf(keyedDomain, null));
	}

	/// <summary>
	/// Verifies that a container that selected SSH holds a capability provider for each facility that the package offers, found the way a host looks for them.
	/// </summary>
	[Fact]
	public void UseSshProtocol_RegistersAProvider_ForEachFacilityThePackageOffers()
	{
		// Arrange
		ServiceCollection services = new();
		Func<IServiceProvider, bool>[] probes =
		[
			static container => container.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>().Any(),
			static container => container.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>().Any(),
		];

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.All(probes, probe => Assert.True(probe(provider)));
		Assert.Equal(probes.Length, CapabilityTypesRegistered(services).Count());
	}

	/// <summary>
	/// Verifies that selecting SSH a second time for the same domain changes no registration: the number of services and the factory are those of the first call.
	/// </summary>
	[Fact]
	public void UseSshProtocol_Twice_ChangesNoRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.UseSshProtocol();
		int registered = services.Count;
		string[] factories = FactoryNamesOf(services, null);

		// Act
		_ = builder.UseSshProtocol();

		// Assert
		Assert.Equal(registered, services.Count);
		Assert.Equal(factories, FactoryNamesOf(services, null));
	}

	/// <summary>
	/// Verifies that selecting SSH for a second domain registers keyed services under the key of that domain only, and registers nothing a second time that every domain shares, an unkeyed transport factory included.
	/// </summary>
	[Fact]
	public void UseSshProtocol_ForASecondDomain_RegistersOnlyKeyedServicesOfThatDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: LAB);
		HashSet<ServiceDescriptor> known = new(services, ReferenceEqualityComparer.Instance);

		// Act
		_ = keyed.UseSshProtocol();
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
	/// Verifies that selecting SSH for the default domain and for a keyed domain leaves the options of NetTiller and the options of SSH valid in both.
	/// </summary>
	[Fact]
	public void UseSshProtocol_InTwoDomains_LeavesTheOptionsValidInBoth()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol();
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Exception? failure = Xunit.Record.Exception(() =>
		{
			_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
			_ = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(LAB);
			_ = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue;
			_ = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().Get(LAB);
		});

		// Assert
		Assert.Null(failure);
		Assert.Empty(ProtocolFindings(provider));
	}

	#endregion

	#region Updating the options of the active protocol

	/// <summary>
	/// Verifies that updating the active SSH protocol applies the options after the ones before it, in the order of the calls, records the update, keeps the selection in force, and reports nothing.
	/// </summary>
	[Fact]
	public void UpdateSshProtocol_WhenSshIsActive_AppliesTheOptionsInOrder_AndRecordsUpdated()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.MaxConcurrentChannels = 5);

		// Act
		INetTillerBuilder returned = builder.UpdateSshProtocol(static options => options.MaxConcurrentChannels = 8);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(8, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.MaxConcurrentChannels);
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER)], ProtocolRecords(provider));
		Assert.Equal([Record("ssh", FeatureAction.Selected, SSH_OWNER), Record("ssh", FeatureAction.Updated, SSH_OWNER)], VerbHistory(provider));
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that updating SSH in a keyed domain changes the options of that domain only.
	/// </summary>
	[Fact]
	public void UpdateSshProtocol_InAKeyedDomain_ChangesTheOptionsOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(static options => options.MaxConcurrentChannels = 2);
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB).UseSshProtocol(static options => options.MaxConcurrentChannels = 3);

		// Act
		_ = lab.UpdateSshProtocol(static options => options.MaxConcurrentChannels = 9);
		using ServiceProvider provider = services.BuildServiceProvider();
		IOptionsMonitor<SshOptions> monitor = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();

		// Assert
		Assert.Equal(2, monitor.CurrentValue.MaxConcurrentChannels);
		Assert.Equal(9, monitor.Get(LAB).MaxConcurrentChannels);
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that updating SSH while another protocol is active, or before any protocol was selected, is a problem with fixed text, changes no option, and fails the options of NetTiller.
	/// </summary>
	/// <param name="telnetActive">Whether Telnet is the active protocol.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UpdateSshProtocol_WhenSshIsNotActive_IsAProblem_AndChangesNoOption(bool telnetActive)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		if (telnetActive)
		{
			_ = builder.UseTelnetProtocol();
		}

		bool ran = false;

		// Act
		_ = builder.UpdateSshProtocol(options =>
		{
			ran = true;
			options.MaxConcurrentChannels = 8;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.False(ran);
		Assert.Equal(new SshOptions().MaxConcurrentChannels, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.MaxConcurrentChannels);
		FeatureFinding problem = Assert.Single(ProtocolFindings(provider), static item => item.Severity == FeatureSeverity.Problem);
		Assert.Equal("ssh", problem.Key);
		Assert.Equal(SSH_OWNER, problem.Owner);
		Assert.Equal("There was nothing to update, so this call changed nothing.", problem.Text);
		Assert.DoesNotContain(CatalogOf(provider).History, static record => record.Action == FeatureAction.Updated);
		_ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
	}

	#endregion

	#region Order with a host protocol of the same name

	/// <summary>
	/// Verifies that a host protocol with the name 'ssh' is never a problem, whichever of the host and the package selects first: the later selection replaces the earlier one and is recorded as information, it is the
	/// one in force, and the options of NetTiller stay valid.
	/// </summary>
	/// <param name="hostFirst">Whether the host selects the name before the verb runs.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseSshProtocol_WithAHostProtocolOfTheSameName_TheLaterSelectionWins_AsInformation_InEitherOrder(bool hostFirst)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		if (hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST_OWNER, TransportDescriptor.ForSshLike(), new DoubleFactory());
		}

		_ = builder.UseSshProtocol();
		if (!hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST_OWNER, TransportDescriptor.ForSshLike(), new DoubleFactory());
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		IReadOnlyList<FeatureFinding> findings = ProtocolFindings(provider);
		Assert.Equal(0, findings.Count(static finding => finding.Severity == FeatureSeverity.Problem));
		Assert.Equal(1, findings.Count(static finding => finding.Severity == FeatureSeverity.Information));
		Assert.Equal(hostFirst ? SSH_OWNER : HOST_OWNER, Assert.Single(ProtocolRecords(provider)).Owner);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that the verbs refuse a missing builder, a missing options delegate of the update, and a blank section name.
	/// </summary>
	[Fact]
	public void TheSshVerbs_RefuseBadArguments()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerSshBuilderExtensions.UseSshProtocol(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerSshBuilderExtensions.UseSshProtocol(null!, "NetTiller:Ssh"));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerSshBuilderExtensions.UpdateSshProtocol(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateSshProtocol(null!));
		_ = Assert.Throws<ArgumentException>(() => builder.UseSshProtocol(" "));
		_ = Assert.Throws<ArgumentException>(() => builder.UseSshProtocol(string.Empty));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory));
	}

	#endregion

	private sealed class DoubleFactory : IDeviceTransportFactory
	{
		public string Name => "stand-in";

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
