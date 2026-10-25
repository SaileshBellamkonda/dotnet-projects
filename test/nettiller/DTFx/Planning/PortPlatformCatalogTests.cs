// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Drivers;
using GoldBull.NetTiller.Profiles.Port;

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for the port-state profiles of the built-in platforms as an orchestration receives them (the reader of the profiles package, port profile activity mapper, recorded data, compiled profile): device-type resolution, transport
/// suffixes, and unsupported platforms.
/// </summary>
/// <remarks>
/// A profile is compiled for each run, so two resolutions of one platform are never the same instance. What the tests that once compared instances now compare is the profile data both resolutions
/// start from (<see cref="PortStateProfile"/>, which the reader of the registry hands out as one instance per platform) and the text the data is recorded as.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortPlatformCatalogTests
{
	private static PortStateProfile? Authored(string deviceType) => AllDrivers.Registry.GetPortStateProfile(deviceType)?.Profile;

	/// <summary>Verifies that letter case and the alias <c>cisco_xe</c> resolve to the same profile as the device type.</summary>
	[Theory]
	[InlineData("cisco_xe")]
	[InlineData("CISCO_IOS")]
	public void Resolve_AliasAndCase_ResolvesTheSameProfileAsTheDeviceType(string deviceType)
	{
		// Act
		PortPlatformProfile? bare = BuiltInPortProfiles.Resolve("cisco_ios");
		PortPlatformProfile? withAliasOrCase = BuiltInPortProfiles.Resolve(deviceType);

		// Assert
		Assert.NotNull(bare);
		Assert.NotNull(withAliasOrCase);
		Assert.Same(Authored("cisco_ios"), Authored(deviceType));
		Assert.Equal(BuiltInPortProfiles.Text("cisco_ios"), BuiltInPortProfiles.Text(deviceType));
		Assert.Equal(bare.StatusCommand("Gi0/1"), withAliasOrCase.StatusCommand("Gi0/1"));
	}

	/// <summary>Verifies that a null, blank, or platform without a port-down profile resolves to no profile.</summary>
	[Theory]
	[InlineData(null)]
	[InlineData("  ")]
	[InlineData("generic")]
	[InlineData("cisco_ioswlc")]
	public void Resolve_UnsupportedOrAbsentDeviceType_ReturnsNull(string? deviceType)
	{
		// Act & Assert
		Assert.Null(BuiltInPortProfiles.Resolve(deviceType));
		Assert.Null(BuiltInPortProfiles.Dto(deviceType));
	}

	/// <summary>Verifies that letter case resolves to the FRRouting profile, and that the FRRouting profile is not shared with another platform.</summary>
	[Theory]
	[InlineData("frr")]
	[InlineData("FRR")]
	public void Resolve_Frr_ResolvesItsOwnProfile(string deviceType)
	{
		// Act
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);

		// Assert
		Assert.NotNull(profile);
		Assert.Same(Authored("frr"), Authored(deviceType));
		Assert.Equal(BuiltInPortProfiles.Text("frr"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotSame(Authored("cisco_ios"), Authored(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("cisco_ios"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("linux"), BuiltInPortProfiles.Text(deviceType));
	}

	/// <summary>
	/// Verifies the FRRouting commands: the singular "show interface" (the plural does not exist), shutdown and no shutdown under "interface", no commit model, and
	/// that remediation is trusted.
	/// </summary>
	[Fact]
	public void Frr_Profile_UsesTheCapturedCommandsAndNoCommitModel()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("frr")!;

		// Act & Assert
		Assert.Equal("show interface eth1", profile.StatusCommand("eth1"));
		Assert.Equal(["show interface eth1"], profile.DiagnosticCommands.Select(template => template("eth1")));
		Assert.Equal(["interface eth1", "shutdown"], PortDownPolicy.ShutdownCommands(profile, "eth1"));
		Assert.Equal(["interface eth1", "no shutdown"], PortDownPolicy.NoShutdownCommands(profile, "eth1"));
		Assert.False(profile.CommitAfter);
		Assert.False(profile.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.Empty(profile.ErrDisabledPatterns);
		Assert.NotNull(profile.NameRegex);
	}

	/// <summary>
	/// Verifies that every pattern of the FRRouting profile is accepted by the linear-time evaluator that classifies device output (no lookaround, backreference,
	/// atomic group, or conditional).
	/// </summary>
	[Fact]
	public void Frr_Profile_PatternsAreSupportedByTheLinearTimeEvaluator()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("frr")!;
		string[] patterns = [.. profile.AdminDownPatterns, .. profile.OperUpPatterns, .. profile.OperDownPatterns, .. profile.ErrDisabledPatterns, .. profile.NotFoundPatterns];

		// Act
		bool valid = PatternEvaluator.TryValidate(patterns, "frr profile", out string? error);

		// Assert
		Assert.True(valid, error);
		Assert.NotEmpty(patterns);
	}

	/// <summary>Verifies that letter case resolves to the Nokia SR Linux profile, that it is not shared with another platform, and that it has no telnet-style key of its own.</summary>
	[Theory]
	[InlineData("nokia_srl")]
	[InlineData("NOKIA_SRL")]
	public void Resolve_NokiaSrl_ResolvesItsOwnProfile(string deviceType)
	{
		// Act
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);

		// Assert
		Assert.NotNull(profile);
		Assert.Same(Authored("nokia_srl"), Authored(deviceType));
		Assert.Equal(BuiltInPortProfiles.Text("nokia_srl"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("frr"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("vyos"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("linux"), BuiltInPortProfiles.Text(deviceType));
	}

	/// <summary>
	/// Verifies the Nokia SR Linux commands: the named "show interface" form (the plain form hides ports that are down), a private-candidate admin-state set with an
	/// absolute path, the commit model with a candidate private to the session, and that remediation is trusted.
	/// </summary>
	[Fact]
	public void NokiaSrl_Profile_UsesTheCapturedCommandsAndAPrivateCommitModel()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("nokia_srl")!;

		// Act & Assert
		Assert.Equal("show interface ethernet-1/1", profile.StatusCommand("ethernet-1/1"));
		Assert.Equal(
			["show interface ethernet-1/1", "show interface ethernet-1/1 detail", "info from state interface ethernet-1/1", "show system lldp neighbor | grep ethernet-1/1"],
			profile.DiagnosticCommands.Select(template => template("ethernet-1/1")));
		Assert.Equal(["set / interface ethernet-1/1 admin-state disable"], PortDownPolicy.ShutdownCommands(profile, "ethernet-1/1"));
		Assert.Equal(["set / interface ethernet-1/1 admin-state enable"], PortDownPolicy.NoShutdownCommands(profile, "ethernet-1/1"));
		Assert.True(profile.CommitAfter);
		Assert.False(profile.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.Empty(profile.ErrDisabledPatterns);
		Assert.NotNull(profile.NameRegex);
		Assert.NotEmpty(profile.ManagementInterfacePatterns);
	}

	/// <summary>
	/// Verifies that every pattern of the Nokia SR Linux profile is accepted by the linear-time evaluator that classifies device output (no lookaround, backreference,
	/// atomic group, or conditional), including the whole-output anchors of the not-found pattern.
	/// </summary>
	[Fact]
	public void NokiaSrl_Profile_PatternsAreSupportedByTheLinearTimeEvaluator()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("nokia_srl")!;
		string[] patterns = [.. profile.AdminDownPatterns, .. profile.OperUpPatterns, .. profile.OperDownPatterns, .. profile.ErrDisabledPatterns, .. profile.NotFoundPatterns, .. profile.ManagementInterfacePatterns];

		// Act
		bool valid = PatternEvaluator.TryValidate(patterns, "nokia_srl profile", out string? error);

		// Assert
		Assert.True(valid, error);
		Assert.NotEmpty(patterns);
	}

	/// <summary>Verifies that letter case resolves to the RouterOS profile, that it is not shared with another platform, and that it has no telnet-style key of its own.</summary>
	[Theory]
	[InlineData("mikrotik_routeros")]
	[InlineData("MIKROTIK_ROUTEROS")]
	public void Resolve_MikroTik_ResolvesItsOwnProfile(string deviceType)
	{
		// Act
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);

		// Assert
		Assert.NotNull(profile);
		Assert.Equal(BuiltInPortProfiles.Text("mikrotik_routeros"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("frr"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("nokia_srl"), BuiltInPortProfiles.Text(deviceType));
		Assert.NotEqual(BuiltInPortProfiles.Text("linux"), BuiltInPortProfiles.Text(deviceType));
	}

	/// <summary>
	/// Verifies the RouterOS commands: the status read is the terse listing of the one interface, without paging (a <c>print</c> pages by row unless it is told not to) and filtered by the name of the interface
	/// (<c>/interface print terse without-paging where name={interface}</c>, as captured: one line for an interface the device has, nothing for one it does not have), the interface is disabled and enabled by name, there is
	/// no commit (a command takes effect when it is entered) and no candidate, and remediation is trusted.
	/// </summary>
	[Fact]
	public void MikroTik_Profile_ReadsTheTerseListingWithoutPagingAndDisablesAndEnablesByName()
	{
		// Arrange
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve("mikrotik_routeros");
		Assert.NotNull(profile);

		// Act
		string status = profile.StatusCommand("vlan-lab");

		// Assert
		Assert.Equal("/interface print terse without-paging where name=vlan-lab", status);
		Assert.Equal(status, profile.DiagnosticCommands[0]("vlan-lab"));
		Assert.Equal(["/interface disable vlan-lab"], PortDownPolicy.ShutdownCommands(profile, "vlan-lab"));
		Assert.Equal(["/interface enable vlan-lab"], PortDownPolicy.NoShutdownCommands(profile, "vlan-lab"));
		Assert.False(profile.CommitAfter);
		Assert.False(profile.SharedCandidate);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.Empty(profile.ErrDisabledPatterns);
	}

	/// <summary>
	/// Verifies that every command the profile reads with is a <c>print</c> that cannot page: RouterOS ignores the size of the terminal, and a <c>print</c> without <c>without-paging</c> stops at a pager prompt that
	/// swallows the next keys.
	/// </summary>
	[Fact]
	public void MikroTik_Profile_EveryDiagnosticPrintAsksForNoPaging()
	{
		// Arrange
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve("mikrotik_routeros");
		Assert.NotNull(profile);

		// Act
		string[] commands = [.. profile.DiagnosticCommands.Select(template => template("vlan-lab"))];

		// Assert
		Assert.NotEmpty(commands);
		Assert.All(commands, static command =>
		{
			if (command.Contains(" print", StringComparison.Ordinal))
			{
				Assert.Contains("without-paging", command, StringComparison.Ordinal);
			}
		});
	}

	/// <summary>
	/// Verifies that every pattern of the RouterOS profile is accepted by the linear-time evaluator that classifies device output (no lookaround, backreference, atomic group, or conditional).
	/// </summary>
	[Fact]
	public void MikroTik_Profile_PatternsAreSupportedByTheLinearTimeEvaluator()
	{
		// Arrange
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve("mikrotik_routeros");
		Assert.NotNull(profile);
		string[] patterns = [.. profile.AdminDownPatterns, .. profile.OperUpPatterns, .. profile.OperDownPatterns, .. profile.ErrDisabledPatterns, .. profile.NotFoundPatterns, .. profile.ManagementInterfacePatterns];

		// Act
		bool valid = PatternEvaluator.TryValidate(patterns, "mikrotik_routeros profile", out string? error);

		// Assert
		Assert.True(valid, error);
		Assert.NotEmpty(patterns);
	}

	/// <summary>Verifies that every platform's diagnostic commands are single-line, read-only, scoped to the interface, and led by the status command.</summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_asa")]
	[InlineData("arista_eos")]
	[InlineData("juniper")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	[InlineData("linux")]
	[InlineData("frr")]
	[InlineData("nokia_srl")]
	[InlineData("mikrotik_routeros")]
	public void DiagnosticCommands_EveryPlatform_AreSingleLineReadOnlyAndInterfaceScoped(string deviceType)
	{
		// Arrange
		const string Name = "Eth1/1";
		string[] readOnlyVerbs = ["show ", "display ", "get ", "diagnose ", "ip ", "ethtool ", "info ", "/interface print "];
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);

		// Act
		string[] commands = [.. profile!.DiagnosticCommands.Select(template => template(Name))];

		// Assert
		Assert.NotEmpty(commands);
		Assert.Equal(profile.StatusCommand(Name), commands[0]);
		Assert.All(commands, command =>
		{
			Assert.DoesNotContain('\n', command);
			Assert.DoesNotContain('\r', command);
			Assert.Contains(Name, command, StringComparison.Ordinal);
			Assert.Contains(readOnlyVerbs, verb => command.StartsWith(verb, StringComparison.Ordinal));
		});
	}
}
