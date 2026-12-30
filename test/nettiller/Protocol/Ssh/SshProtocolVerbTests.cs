// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Protocol.Telnet;

using Microsoft.Extensions.Configuration;

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the session protocol verbs of the SSH package and what they do beside the verbs of the Telnet package: the protocol is exclusive in a credential domain, a second selection replaces the first with what it
/// owned, the domains select independently, the options of the active protocol are updated in place, and every verb records itself in the feature log under the name of the assembly that defines it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SshProtocolVerbTests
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
	/// Verifies that selecting SSH adds the three capability providers of the package to the whole container, records them on the capability-provider seam under the owner of Core, which defines the verb that adds them, and that a keyed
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
		Assert.Equal(["IDeviceChannelProvider.SshDeviceChannelCapabilityProvider", "IFileTransferProvider.ScpCapabilityProvider", "ISshChannelProvider.SshChannelCapabilityProvider"], [.. providers.Select(static record => record.Key).Order(StringComparer.Ordinal)]);
		Assert.All(providers, static record => Assert.Equal(FeatureScope.Container, record.Scope));
		Assert.All(providers, static record => Assert.Equal("GoldBull.NetTiller.Core", record.Owner));
		Assert.DoesNotContain(CatalogOf(provider).Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal(keyed ? 3 : 0, CatalogOf(provider).Findings.Count(static finding => finding.Seam == FeatureSeams.CAPABILITY_PROVIDER && finding.Severity == FeatureSeverity.Information));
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

	#region Registrations

	/// <summary>
	/// Verifies that selecting SSH registers one factory named ssh and capability providers for exactly three facilities, the SSH channel provider, the neutral channel provider and the SCP file transfer provider, and for no other.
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
		Assert.Equal(ByName([typeof(ISshChannelProvider), typeof(IDeviceChannelProvider), typeof(IFileTransferProvider)]), ByName(CapabilityTypesRegistered(services)));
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
		_ = Assert.IsType<SshDeviceChannelCapabilityProvider>(Assert.Single(provider.GetServices<IDeviceCapabilityProvider<IDeviceChannelProvider>>()));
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
			static container => container.GetServices<IDeviceCapabilityProvider<IDeviceChannelProvider>>().Any(),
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
				// The SSH client of the domain has a name of its own, which holds the domain key. What a builder of the library keeps for one side only is keyed by that name and the side.
				string client = SshClientStack.NameFor(LAB);
				Assert.Contains(descriptor.ServiceKey?.ToString(), (string?[])[LAB, client, $"Key {{ Name = {client}, Role = Client }}"]);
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
