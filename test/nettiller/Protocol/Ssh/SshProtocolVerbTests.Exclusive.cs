// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Telnet;

using Microsoft.Extensions.Configuration;

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class SshProtocolVerbTests
{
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
}
