// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="PortDownPolicy"/>: the built-in deny list, the allow/deny overrides, the platform opt-ins, and
/// <see cref="PortDownPolicy.RequiresOperatorAfter"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownPolicyTests
{
	private static PortDownInputV2 InputFor(string deviceType, bool useBuiltInDenyList = true, IReadOnlyList<string>? allow = null, IReadOnlyList<string>? deny = null, bool allowSharedCandidateCommit = false)
		=> new(new DeviceTargetV2("r1", "r1", DeviceType: deviceType), ["x"])
		{
			UseBuiltInDenyList = useBuiltInDenyList,
			AllowPatterns = allow,
			DenyPatterns = deny,
			AllowSharedCandidateCommit = allowSharedCandidateCommit,
		};

	private static PortDownOutcome? Evaluate(string deviceType, string interfaceName, PortDownInputV2? input = null)
	{
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);
		Assert.NotNull(profile);
		return PortDownPolicy.Evaluate(input ?? InputFor(deviceType), profile, interfaceName);
	}

	/// <summary>Verifies that the built-in deny list blocks every name family it documents, including the short forms and sub-interfaces.</summary>
	[Theory]
	[InlineData("Lo0")]
	[InlineData("Loopback0")]
	[InlineData("Vl10")]
	[InlineData("Vlan100")]
	[InlineData("Vlanif100")]
	[InlineData("BDI10")]
	[InlineData("Tu0")]
	[InlineData("Tunnel1")]
	[InlineData("Po1")]
	[InlineData("Po1.100")]
	[InlineData("BE1")]
	[InlineData("Bundle-Ether1.100")]
	[InlineData("Eth-Trunk1")]
	[InlineData("mgmt0")]
	[InlineData("MgmtEth0/RP0/CPU0/0")]
	[InlineData("MEth0/0/1")]
	[InlineData("fxp0")]
	[InlineData("me0")]
	[InlineData("irb.100")]
	[InlineData("st0.0")]
	[InlineData("gr-0/0/0")]
	[InlineData("NULL0")]
	public void Evaluate_BuiltInDenyList_BlocksEveryDocumentedNameFamily(string interfaceName)
	{
		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("cisco_ios", interfaceName));
	}

	/// <summary>Verifies that ordinary data interface names are never blocked by the built-in deny list.</summary>
	[Theory]
	[InlineData("GigabitEthernet0/1")]
	[InlineData("TenGigabitEthernet1/0/1")]
	[InlineData("Ethernet1/1")]
	[InlineData("ge-0/0/1")]
	[InlineData("xe-0/0/0")]
	[InlineData("et-0/0/0")]
	[InlineData("Pos0/1")]
	public void Evaluate_OrdinaryDataInterfaces_AreNeverBlockedByTheBuiltInDenyList(string interfaceName)
	{
		// Act & Assert
		Assert.Null(Evaluate("cisco_ios", interfaceName));
	}

	/// <summary>Verifies that disabling the built-in deny list leaves a normally-blocked name to the caller's own patterns.</summary>
	[Fact]
	public void Evaluate_BuiltInDenyListDisabled_LetsALoopbackThrough()
	{
		// Act & Assert
		Assert.Null(Evaluate("cisco_ios", "Lo0", InputFor("cisco_ios", useBuiltInDenyList: false)));
	}

	/// <summary>
	/// Verifies that eth0, which carries the SSH management path of a containerlab FRRouting node, is protected on the frr platform (also as a sub-interface and in any
	/// case) while a data port is not.
	/// </summary>
	[Theory]
	[InlineData("eth0", PortDownOutcome.SkippedByPolicy)]
	[InlineData("ETH0", PortDownOutcome.SkippedByPolicy)]
	[InlineData("eth0.100", PortDownOutcome.SkippedByPolicy)]
	[InlineData("eth1", null)]
	[InlineData("eth10", null)]
	[InlineData("eth01", null)]
	public void Evaluate_Frr_ProtectsTheManagementInterfaceOnly(string interfaceName, PortDownOutcome? expected)
	{
		// Act & Assert
		Assert.Equal(expected, Evaluate("frr", interfaceName));
	}

	/// <summary>Verifies that the FRRouting management protection is part of the built-in deny list: it is switched off with it, and the caller's allow list does not lift it.</summary>
	[Fact]
	public void Evaluate_FrrManagementInterface_FollowsTheBuiltInDenyListSwitch()
	{
		// Act & Assert
		Assert.Null(Evaluate("frr", "eth0", InputFor("frr", useBuiltInDenyList: false)));
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("frr", "eth0", InputFor("frr", allow: ["^eth"])));
	}

	/// <summary>
	/// Verifies that on Nokia SR Linux the management interface (<c>mgmt0</c>, the SSH path) and the system loopback (<c>system0</c>, with or without a subinterface) are
	/// never remediated, and that a data port is.
	/// </summary>
	[Theory]
	[InlineData("mgmt0", PortDownOutcome.SkippedByPolicy)]
	[InlineData("mgmt0.0", PortDownOutcome.SkippedByPolicy)]
	[InlineData("system0", PortDownOutcome.SkippedByPolicy)]
	[InlineData("system0.0", PortDownOutcome.SkippedByPolicy)]
	[InlineData("ethernet-1/1", null)]
	[InlineData("ethernet-1/48", null)]
	public void Evaluate_NokiaSrl_ProtectsTheManagementInterfaceAndTheSystemLoopbackOnly(string interfaceName, PortDownOutcome? expected)
	{
		// Act & Assert
		Assert.Equal(expected, Evaluate("nokia_srl", interfaceName));
	}

	/// <summary>
	/// Verifies that the SR Linux protection of <c>system0</c> is part of the built-in deny list (it is switched off with it) and platform-specific: <c>system0</c> is an
	/// ordinary name on VyOS, and that the SR Linux profile needs no shared-candidate opt-in (its candidate is private) and no explicit allow.
	/// </summary>
	[Fact]
	public void Evaluate_NokiaSrlSystemLoopback_FollowsTheBuiltInDenyListSwitchAndStaysOnThatPlatform()
	{
		// Act & Assert
		Assert.Null(Evaluate("nokia_srl", "system0", InputFor("nokia_srl", useBuiltInDenyList: false)));
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("nokia_srl", "system0", InputFor("nokia_srl", allow: ["^system"])));
		Assert.Null(Evaluate("vyos", "system0"));
		Assert.Null(Evaluate("nokia_srl", "ethernet-1/1"));
	}

	/// <summary>
	/// Verifies that on MikroTik RouterOS the loopback (<c>lo</c>), which the built-in deny list covers, is never remediated, that a data port and the VLAN, the bridge and the tunnel of the captures are, and that no
	/// shared-candidate opt-in or explicit allow is needed (a command takes effect when it is entered).
	/// </summary>
	[Theory]
	[InlineData("lo", PortDownOutcome.SkippedByPolicy)]
	[InlineData("ether2", null)]
	[InlineData("vlan-lab", null)]
	[InlineData("br-lab", null)]
	[InlineData("eoip-lab", null)]
	public void Evaluate_MikroTik_ProtectsTheLoopbackOnly(string interfaceName, PortDownOutcome? expected)
	{
		// Act & Assert
		Assert.Equal(expected, Evaluate("mikrotik_routeros", interfaceName));
	}

	/// <summary>Verifies that the RouterOS interface names (<c>ether1</c>, <c>vlan-lab</c>, <c>lo</c>) pass the strict interface-name grammar a command is built from, and that a name that would end the command does not.</summary>
	[Theory]
	[InlineData("ether1", true)]
	[InlineData("vlan-lab", true)]
	[InlineData("lo", true)]
	[InlineData("ether1; /system reboot", false)]
	[InlineData("ether1 where", false)]
	[InlineData("\"ether1\"", false)]
	public void IsValidInterfaceName_MikroTikNames_FollowTheGrammar(string name, bool expected)
	{
		// Act & Assert
		Assert.NotNull(BuiltInPortProfiles.Resolve("mikrotik_routeros"));
		Assert.Equal(expected, PortDownInputValidation.IsValidInterfaceName(name));
	}

	/// <summary>Verifies that the SR Linux interface names (<c>ethernet-1/1</c>, <c>mgmt0</c>) pass the strict interface-name grammar a command is built from.</summary>
	[Theory]
	[InlineData("ethernet-1/1", true)]
	[InlineData("ethernet-1/48", true)]
	[InlineData("mgmt0", true)]
	[InlineData("ethernet-1/1; quit", false)]
	[InlineData("ethernet-1/1 | grep x", false)]
	public void IsValidInterfaceName_NokiaSrlNames_FollowTheGrammar(string name, bool expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortDownInputValidation.IsValidInterfaceName(name));
	}

	/// <summary>
	/// Verifies that the management name of the frr platform is not added to the platform-independent deny list: eth0 is not blocked on VyOS or on Linux (which only
	/// asks for an explicit allow match), as before. Changing that is a behaviour change left to the operator.
	/// </summary>
	[Fact]
	public void Evaluate_Eth0OnOtherPlatforms_IsNotBlockedByTheBuiltInDenyList()
	{
		// Act & Assert
		Assert.Null(Evaluate("vyos", "eth0"));
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("linux", "eth0"));
		Assert.Null(Evaluate("linux", "eth0", InputFor("linux", allow: ["^eth0$"])));
	}

	/// <summary>Verifies that Junos remediation is refused without the shared-candidate opt-in, and allowed with it.</summary>
	[Fact]
	public void Evaluate_Junos_RequiresSharedCandidateOptIn()
	{
		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedRequiresOptIn, Evaluate("juniper_junos", "ge-0/0/1"));
		Assert.Null(Evaluate("juniper_junos", "ge-0/0/1", InputFor("juniper_junos", allowSharedCandidateCommit: true)));
	}

	/// <summary>Verifies that Linux remediation is refused without an explicit allow match, and allowed once the interface matches one.</summary>
	[Fact]
	public void Evaluate_Linux_RequiresAnExplicitAllowMatch()
	{
		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("linux", "eth1"));
		Assert.Null(Evaluate("linux", "eth1", InputFor("linux", allow: ["^eth1$"])));
	}

	/// <summary>Verifies that a platform whose remediation is not trusted refuses it regardless of every other check.</summary>
	[Fact]
	public void Evaluate_PlatformDoesNotSupportRemediation_IsAlwaysSkippedByPolicy()
	{
		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("paloalto_panos", "ethernet1/1"));
	}

	/// <summary>
	/// Verifies that RequiresOperatorAfter flags an unconfirmed outcome and a failure that left the device in an unknown state (the change or part of it is still there), and nothing that ended in a known state.
	/// </summary>
	[Theory]
	[InlineData(ConfigPushOutcome.Applied, false, false, false)]
	[InlineData(ConfigPushOutcome.AlreadyApplied, false, false, false)]
	[InlineData(ConfigPushOutcome.RolledBack, false, false, false)]
	[InlineData(ConfigPushOutcome.NotApplied, false, false, false)]
	[InlineData(ConfigPushOutcome.Failed, false, false, false)]
	[InlineData(ConfigPushOutcome.Failed, true, false, true)]
	[InlineData(ConfigPushOutcome.Failed, false, true, true)]
	[InlineData(ConfigPushOutcome.Failed, true, true, true)]
	[InlineData(ConfigPushOutcome.Unknown, false, false, true)]
	public void RequiresOperatorAfter_ClassifiesEachOutcome(ConfigPushOutcome outcome, bool partiallyApplied, bool changeApplied, bool expected)
	{
		// Arrange
		ConfigPushResultV2 result = new("r1", outcome) { PartiallyApplied = partiallyApplied, ChangeApplied = changeApplied };

		// Act & Assert
		Assert.Equal(expected, PortDownPolicy.RequiresOperatorAfter(result));
	}

	/// <summary>Verifies that the short management and null forms are blocked by the built-in deny list.</summary>
	[Theory]
	[InlineData("Ma1")]
	[InlineData("Mg0")]
	[InlineData("Nu0")]
	public void Evaluate_ShortManagementAndNullForms_AreBlocked(string interfaceName)
	{
		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Evaluate("cisco_ios", interfaceName));
	}

	/// <summary>Verifies that a deny pattern written for the full name blocks an abbreviation once the device's name is known.</summary>
	[Fact]
	public void Evaluate_AbbreviationWithDeviceNameOnDenyList_IsBlocked()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("cisco_ios")!;
		PortDownInputV2 input = InputFor("cisco_ios", deny: ["^GigabitEthernet1/0/48$"]);

		// Act & Assert
		Assert.Null(PortDownPolicy.Evaluate(input, profile, "Gi1/0/48"));
		Assert.Equal(PortDownOutcome.SkippedByPolicy, PortDownPolicy.Evaluate(input, profile, "Gi1/0/48", "GigabitEthernet1/0/48"));
	}

	/// <summary>Verifies that an abbreviation whose full name is a management interface is blocked by the built-in deny list.</summary>
	[Fact]
	public void Evaluate_AbbreviationWhoseDeviceNameIsManagement_IsBlocked()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("arista_eos")!;

		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, PortDownPolicy.Evaluate(InputFor("arista_eos"), profile, "Mx1", "Management1"));
	}

	/// <summary>Verifies that an allow pattern written for the full name admits an abbreviation once the device's name is known.</summary>
	[Fact]
	public void Evaluate_AbbreviationWithDeviceNameOnAllowList_IsAllowed()
	{
		// Arrange
		PortPlatformProfile profile = BuiltInPortProfiles.Resolve("cisco_ios")!;
		PortDownInputV2 input = InputFor("cisco_ios", allow: ["^GigabitEthernet0/"]);

		// Act & Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, PortDownPolicy.Evaluate(input, profile, "Gi0/1"));
		Assert.Null(PortDownPolicy.Evaluate(input, profile, "Gi0/1", "GigabitEthernet0/1"));
	}

	/// <summary>Verifies that a single pattern is returned as it is, with no wrapper around it.</summary>
	[Fact]
	public void CombinePatterns_OnePattern_IsReturnedUnchanged()
	{
		// Act
		string combined = PortDownPolicy.CombinePatterns(["administratively down"]);

		// Assert
		Assert.Equal("administratively down", combined);
	}

	/// <summary>Verifies that several patterns become one alternation in which each is wrapped on its own, so that an alternation inside one pattern cannot reach into its neighbour.</summary>
	[Fact]
	public void CombinePatterns_SeveralPatterns_AreWrappedAndJoinedByAnAlternation()
	{
		// Act
		string first = PortDownPolicy.CombinePatterns(["admin(istratively)? down", "^err-disabled$", "a|b"]);
		string second = PortDownPolicy.CombinePatterns(["x", "y"]);

		// Assert
		Assert.Equal("(?:admin(istratively)? down)|(?:^err-disabled$)|(?:a|b)", first);
		Assert.Equal("(?:x)|(?:y)", second);
	}

	/// <summary>Verifies that the combined pattern matches the output that any one of the patterns matches, and no other.</summary>
	/// <param name="output">The output to match.</param>
	/// <param name="expected">Whether the combined pattern matches it.</param>
	[Theory]
	[InlineData("Gi0/1 is administratively down", true)]
	[InlineData("Gi0/1 is err-disabled", true)]
	[InlineData("Gi0/1 is up", false)]
	public void CombinePatterns_SeveralPatterns_MatchTheOutputOfEitherPattern(string output, bool expected)
	{
		// Arrange
		Regex combined = new(PortDownPolicy.CombinePatterns(["administratively down", "err-disabled"]), RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, Regex.InfiniteMatchTimeout);

		// Act & Assert
		Assert.Equal(expected, combined.IsMatch(output));
	}
}
