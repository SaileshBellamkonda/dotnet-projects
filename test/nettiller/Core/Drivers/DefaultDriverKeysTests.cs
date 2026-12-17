// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the keys of the built-in registry and the descriptions of the platforms agree. The registration of the built-in set registers each name of a platform (<see cref="PlatformDescriptor.Name"/> and
/// <see cref="PlatformDescriptor.Aliases"/>) as one key, and nothing else, so this class is what makes a drift between the two, or a key that carries a protocol, fail the build.
/// </summary>
/// <remarks>
/// The check of the keys of one platform is the keys scenario of the driver contract suite (<see cref="DriverContractScenarios"/>). This class runs it for every built-in platform and keeps what only the
/// built-in set has: its 24 keys, and the absence of a class that served a protocol.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultDriverKeysTests
{
	/// <summary>
	/// Verifies that the built-in registry holds exactly the 24 base keys (16 platform names and 8 aliases), sorted, and that none of them carries a protocol suffix.
	/// </summary>
	[Fact]
	public void DefaultRegistry_HoldsExactlyTheTwentyFourBaseKeys()
	{
		// Arrange
		// The platforms of NetTiller.Core, and the keys that the vendor packages supply: one for each of MikroTik, Nokia, PaloAlto and Fortinet, two for Juniper (the platform and its alias), three for Huawei (its two platforms and the alias of the first), one for each of Linux, Frr and Arista, three for Vyos (its platform and its two aliases) and six for Cisco (IOS with its two aliases, IOS XR, NX-OS and the ASA).
		string[] expected = [.. DefaultDrivers.Platforms.SelectMany(static platform => platform.Aliases.Prepend(platform.Name)).Concat(["mikrotik_routeros", "nokia_srl", "paloalto_panos", "juniper_junos", "juniper", "fortinet", "huawei", "huawei_vrp", "huawei_vrpv8", "linux", "frr", "vyos", "vyatta_vyos", "brocade_vyos", "arista_eos", "cisco_ios", "cisco_xe", "cisco_ioswlc", "cisco_xr", "cisco_nxos", "cisco_asa"]).Order(StringComparer.Ordinal)];

		// Act
		IReadOnlyList<string> keys = AllDrivers.Registry.DeviceTypes;

		// Assert
		Assert.Equal(24, keys.Count);
		Assert.Equal(expected, keys);
		Assert.DoesNotContain(keys, static key => key.EndsWith("_ssh", StringComparison.Ordinal) || key.EndsWith("_telnet", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the assembly of the core holds no driver class that serves one protocol of a platform: one registration serves both protocols, because the Telnet login is the base hook driven by the description.
	/// </summary>
	[Fact]
	public void CoreAssembly_HoldsNoDriverClassForAProtocol()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;
		Type[] concrete = [.. typeof(DeviceDriver).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(DeviceDriver)) && !type.IsAbstract)];
		(Type Type, string Platform)[] served = [.. registry.DeviceTypes.Select(key => registry.Resolve(key)).Select(static driver => (driver.GetType(), driver.Platform.Name)).Distinct()];
		string[] protocolNames = ["ssh", "telnet"];

		// Act
		Type[] registered = [.. served.Select(static pair => pair.Type)];
		Type[] unregistered = [.. concrete.Except(registered).Where(type => !registered.Any(other => other.IsSubclassOf(type)))];
		Type[] namedAfterAProtocol = [.. concrete.Where(type => protocolNames.Any(name => type.Name.EndsWith(name + "Driver", StringComparison.OrdinalIgnoreCase)))];

		// Assert: every driver class is the one registration of a platform, and no platform is served by two classes, which is what a class for one protocol of a platform would be.
		Assert.Empty(unregistered);
		Assert.Empty(namedAfterAProtocol);
		Assert.Equal(served.Length, served.Select(static pair => pair.Type).Distinct().Count());
		Assert.Equal(served.Length, served.Select(static pair => pair.Platform).Distinct().Count());
	}

	/// <summary>
	/// Verifies that the types that once named or served a protocol are gone from the assembly of the core, by their full name and by their name in any namespace: the helpers that cut a protocol suffix from a device
	/// type, the transport kind and its names, the list of supported protocols, the channel types of the Ssh package, the driver class of a Telnet login and the login model that only Telnet used. The key of a platform is
	/// registered as it is, a protocol is a key that its package owns, and the core describes a login by its style.
	/// </summary>
	/// <param name="typeName">The full name of the deleted type.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Core.Drivers.DeviceTypeNames")]
	[InlineData("GoldBull.NetTiller.Core.Features.DriverKeyShape")]
	[InlineData("GoldBull.NetTiller.Core.Drivers.DeviceTransportKind")]
	[InlineData("GoldBull.NetTiller.Core.Transport.DeviceTransportNames")]
	[InlineData("GoldBull.NetTiller.Core.Drivers.ISupportedProtocols")]
	[InlineData("GoldBull.NetTiller.Core.Transport.ISshChannel")]
	[InlineData("GoldBull.NetTiller.Core.Transport.ISshChannelProvider")]
	[InlineData("GoldBull.NetTiller.Core.Transport.SshChannelCapabilities")]
	[InlineData("GoldBull.NetTiller.Core.Transport.SshChannelExit")]
	[InlineData("GoldBull.NetTiller.Core.Transport.SshChannelKind")]
	[InlineData("GoldBull.NetTiller.Core.Transport.SshChannelOptions")]
	[InlineData("GoldBull.NetTiller.Core.Drivers.TelnetLoginSpec")]
	[InlineData("GoldBull.NetTiller.Core.Drivers.HuaweiTelnetDriver")]
	public void CoreAssembly_HoldsNoTypeOfTheRemovedProtocolModel(string typeName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(typeName);
		Assembly core = typeof(DeviceDriver).Assembly;
		string simpleName = typeName[(typeName.LastIndexOf('.') + 1)..];

		// Act
		Type? type = core.GetType(typeName);
		Type[] sameName = [.. core.GetTypes().Where(candidate => candidate.Name == simpleName)];

		// Assert
		Assert.Null(type);
		Assert.Empty(sameName);
	}

	/// <summary>
	/// Verifies that the members that once named or carried a protocol are gone from the types that declared them: the closed transport list, the emulated key and the supported-protocols list, the transport kind, the
	/// consent switch for custom transports, the closed protocol tag constants, the Telnet-named login model, the SCP-named path check and the NETCONF-named transcript kind.
	/// </summary>
	/// <param name="owner">The type that declared the member.</param>
	/// <param name="memberName">The name of the removed member.</param>
	[Theory]
	[InlineData(typeof(NetTillerOptions), "AllowCustomTransports")]
	[InlineData(typeof(TransportDescriptor), "Kind")]
	[InlineData(typeof(TransportDescriptor), "EmulatedKey")]
	[InlineData(typeof(PlatformDescriptor), "Transports")]
	[InlineData(typeof(PlatformDescriptor), "TelnetLogin")]
	[InlineData(typeof(DeviceDriver), "SupportedProtocols")]
	[InlineData(typeof(DeviceDriver), "TelnetLoginAsync")]
	[InlineData(typeof(DescriptorFlows), "TelnetLoginAsync")]
	[InlineData(typeof(DeviceCapabilityContext), "TransportKind")]
	[InlineData(typeof(NetTillerTelemetryNames), "PROTOCOL_SSH")]
	[InlineData(typeof(NetTillerTelemetryNames), "PROTOCOL_TELNET")]
	[InlineData(typeof(NetTillerTelemetryNames), "Protocols")]
	[InlineData(typeof(FileTransferCommandSet), "ValidateScpPath")]
	[InlineData(typeof(TranscriptKind), "NetConf")]
	[InlineData(typeof(TranscriptKind), "Rpc")]
	public void CoreAssembly_HoldsNoMemberOfTheRemovedProtocolModel(Type owner, string memberName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(owner);
		BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

		// Act
		MemberInfo[] members = owner.GetMember(memberName, declared);

		// Assert
		Assert.Empty(members);
	}

	/// <summary>
	/// Verifies that, for every platform of the built-in registry, the registered keys are exactly the platform name and its aliases.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DefaultRegistry_RegistersTheNameAndTheAliasesOfEveryPlatform()
	{
		// Arrange
		ContractScenario<IDriverContractHarness> keys = DriverContractScenarios.Find("Keys_OfThePlatform_AreRegisteredAsTheNameAndTheAliases");

		// Act / Assert
		Assert.NotEmpty(BuiltInDriverHarness.PlatformNamesOf(AllDrivers.Registry));
		foreach (string platform in BuiltInDriverHarness.PlatformNamesOf(AllDrivers.Registry))
		{
			await using BuiltInDriverHarness harness = BuiltInDriverHarness.For(AllDrivers.Registry, platform);
			await keys.RunAsync(harness, TestSessions.Token);
		}
	}

	/// <summary>
	/// Verifies that the family of MikroTik RouterOS registers the name of its platform and nothing else (SSH only, no alias).
	/// </summary>
	[Fact]
	public void DefaultRegistry_RegistersTheOneKeyOfTheMikroTikPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		string[] keys = [.. registry.DeviceTypes.Where(key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.Name == "mikrotik_routeros").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["mikrotik_routeros"], keys);
	}
}
