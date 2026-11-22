// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="PortStateClassifier"/>: state classification per platform, and the incomplete-output and empty-output guards.
/// </summary>
/// <remarks>
/// The sample command output below is representative of each platform's long-standing, publicly documented CLI convention (see the
/// built-in port-state profiles of the profiles package, <c>PortStateProfile</c>); it is not captured from a real device and should be checked against one before the
/// patterns it exercises are relied on in production. The exception is FRRouting (<c>frr</c>): its rows use the text a real <c>vtysh</c> printed (see
/// <see cref="FrrVtyshCaptures"/>), except where a row is marked as taken from FRR's source. So is Nokia SR Linux (<c>nokia_srl</c>), whose rows use the text a real
/// SR Linux CLI printed (see <see cref="SrLinuxCaptures"/>).
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateClassifierTests
{
	private static PortPlatformProfile Profile(string deviceType)
	{
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);
		Assert.NotNull(profile);
		return profile;
	}

	/// <summary>Verifies IOS classification, including err-disabled.</summary>
	[Theory]
	[InlineData("GigabitEthernet0/1 is administratively down, line protocol is down", PortState.AdminDown)]
	[InlineData("GigabitEthernet0/1 is up, line protocol is up", PortState.Up)]
	[InlineData("GigabitEthernet0/1 is up, line protocol is down (notconnect)", PortState.OperDown)]
	[InlineData("                                    ^\n% Invalid input detected at '^' marker.", PortState.NotFound)]
	[InlineData("GigabitEthernet0/1 is down, line protocol is down (err-disabled)", PortState.ErrDisabled)]
	public void Classify_Ios_ClassifiesEachState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("cisco_ios"), output, false));
	}

	/// <summary>Verifies NX-OS classification, including that "admin state is up" on a down port is never read as the interface being up.</summary>
	[Theory]
	[InlineData("Ethernet1/1 is down (Link not connected)\n admin state is up, Dedicated Interface", PortState.OperDown)]
	[InlineData("Ethernet1/1 is up\n admin state is up, Dedicated Interface", PortState.Up)]
	[InlineData("Ethernet1/1 is down (Administratively down)\n admin state is down, Dedicated Interface", PortState.AdminDown)]
	[InlineData("Ethernet1/1 is down (err-disabled)", PortState.ErrDisabled)]
	public void Classify_NxOs_ClassifiesEachStateWithoutMatchingAdminStateIsUp(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("cisco_nxos"), output, false));
	}

	/// <summary>Verifies Junos classification, including both the "Disabled" and "Administratively down" admin-down wordings.</summary>
	[Theory]
	[InlineData("Physical interface: ge-0/0/1, Enabled, Physical link is Up", PortState.Up)]
	[InlineData("Physical interface: ge-0/0/1, Enabled, Physical link is Down", PortState.OperDown)]
	[InlineData("Physical interface: ge-0/0/1, Administratively down, Physical link is Down", PortState.AdminDown)]
	[InlineData("Physical interface: ge-0/0/1, Disabled, Physical link is Down", PortState.AdminDown)]
	[InlineData("error: device ge-0/0/99 not found", PortState.NotFound)]
	public void Classify_Junos_ClassifiesEachState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("juniper_junos"), output, false));
	}

	/// <summary>Verifies Linux classification from the kernel's own "ip link" flag list, distinguishing no-carrier from administratively down.</summary>
	[Theory]
	[InlineData("2: eth1: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc mq state UP mode DEFAULT group default qlen 1000", PortState.Up)]
	[InlineData("2: eth1: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000", PortState.OperDown)]
	[InlineData("2: eth1: <BROADCAST,MULTICAST> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000", PortState.AdminDown)]
	[InlineData("Device \"eth9\" does not exist.", PortState.NotFound)]
	[InlineData("ip: can't find device 'eth9'", PortState.NotFound)]
	public void Classify_Linux_ClassifiesEachStateFromTheFlagList(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("linux"), output, false));
	}

	/// <summary>Verifies VyOS classification, whose output shares Linux's flag-list convention without the "N: " index prefix.</summary>
	[Theory]
	[InlineData("eth1: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc mq state UP mode DEFAULT group default qlen 1000", PortState.Up)]
	[InlineData("eth1: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000", PortState.OperDown)]
	[InlineData("eth1: <BROADCAST,MULTICAST> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000", PortState.AdminDown)]
	public void Classify_VyOs_ClassifiesEachStateFromTheFlagList(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("vyos"), output, false));
	}

	/// <summary>
	/// Verifies FRRouting classification from the text a real vtysh printed (FRR 10.7.1): a port that lost its carrier ("is up, line protocol is down") is
	/// operationally down, not administratively down, and an operator's shutdown ("is down", never "administratively") is administratively down.
	/// </summary>
	[Theory]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_UP, PortState.Up)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_UP_AFTER_NO_SHUTDOWN, PortState.Up)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN, PortState.OperDown)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN, PortState.AdminDown)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_MISSING, PortState.NotFound)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACES_PLURAL, PortState.NotFound)]
	public void Classify_Frr_ClassifiesEachCapturedState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("frr"), output, false));
	}

	/// <summary>Verifies that the FRRouting classification is the same for the \r\n line ends the device sends on the wire.</summary>
	[Theory]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_UP, PortState.Up)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN, PortState.OperDown)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN, PortState.AdminDown)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_MISSING, PortState.NotFound)]
	public void Classify_Frr_WithCrLfLineEnds_ClassifiesTheSame(string output, PortState expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(output);

		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("frr"), output.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n", false));
	}

	/// <summary>
	/// Verifies that the other rejections vtysh has (taken from FRR's source, not captured) are never read as a link that is down: otherwise remediation would act on
	/// a command the device refused.
	/// </summary>
	[Theory]
	[InlineData("% Command incomplete: show interface")]
	[InlineData("% Ambiguous command: show interface e")]
	public void Classify_Frr_OtherRejections_AreNotFound(string output)
	{
		// Act & Assert
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(Profile("frr"), output, false));
	}

	/// <summary>Gets the captured Nokia SR Linux status texts with the state the profile must classify each as.</summary>
	/// <returns>One row per captured text.</returns>
	public static TheoryData<string, PortState> SrLinuxStates() => new()
	{
		{ SrLinuxCaptures.ShowInterfaceUp, PortState.Up },
		{ SrLinuxCaptures.ShowInterfaceUpWithSubinterface, PortState.Up },
		{ SrLinuxCaptures.ShowInterfaceMgmt0, PortState.Up },
		{ SrLinuxCaptures.ShowInterfacePeerDown, PortState.OperDown },
		{ SrLinuxCaptures.ShowInterfaceAdminDown, PortState.AdminDown },
		{ SrLinuxCaptures.ShowInterfaceMissing, PortState.NotFound },
		{ SrLinuxCaptures.ParsingError, PortState.NotFound },
		{ SrLinuxCaptures.ShowInterfaceNameRefused, PortState.NotFound },
	};

	/// <summary>
	/// Verifies Nokia SR Linux classification from the text a real SR Linux 26.7.2 printed: a port whose peer took the link down ("is down, reason lower-layer-down") is
	/// operationally down, not administratively down; a port the device does not have prints only the two rule lines, and a rejected command prints "Parsing error:", and
	/// both are "not found" so that remediation never acts on them.
	/// </summary>
	[Theory]
	[MemberData(nameof(SrLinuxStates))]
	public void Classify_NokiaSrl_ClassifiesEachCapturedState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("nokia_srl"), output, false));
	}

	/// <summary>Verifies that the Nokia SR Linux classification is the same for the \r\n line ends the device sends on the wire.</summary>
	[Theory]
	[MemberData(nameof(SrLinuxStates))]
	public void Classify_NokiaSrl_WithCrLfLineEnds_ClassifiesTheSame(string output, PortState expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(output);

		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("nokia_srl"), output.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n", false));
	}

	/// <summary>
	/// Verifies that an indented subinterface line is never read as the state of the port: "  ethernet-1/1.0 is up" under a port that is down must not make it "up", so
	/// the pattern is anchored flush left; the port header decides, and without a header nothing is known. The texts here are constructed from the captured shapes (a down header over an up
	/// subinterface line, and a subinterface line alone), not captured themselves.
	/// </summary>
	[Fact]
	public void Classify_NokiaSrl_AnIndentedSubinterfaceLine_IsNotReadAsThePortBeingUp()
	{
		// Arrange
		string output = "ethernet-1/1 is down, reason lower-layer-down\n  ethernet-1/1.0 is up\n";

		// Act & Assert
		Assert.Equal(PortState.OperDown, PortStateClassifier.Classify(Profile("nokia_srl"), output, false));
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile("nokia_srl"), "  ethernet-1/1.0 is up\n", false));
	}

	/// <summary>Verifies that empty output and output cut at the limit are Unknown on SR Linux as everywhere, never "not found" from the whole-output pattern.</summary>
	[Theory]
	[InlineData("", false, PortState.Unknown)]
	[InlineData("  \n", false, PortState.Unknown)]
	[InlineData("ethernet-1/1 is up, speed 25G, type None", true, PortState.Unknown)]
	public void Classify_NokiaSrl_EmptyOrIncompleteOutput_IsUnknown(string output, bool incomplete, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("nokia_srl"), output, incomplete));
	}

	/// <summary>Verifies Huawei VRP classification, including "ERROR DOWN" as err-disabled rather than an operator's shutdown.</summary>
	[Theory]
	[InlineData("GigabitEthernet0/0/1 current state : UP\nLine protocol current state : UP", PortState.Up)]
	[InlineData("GigabitEthernet0/0/1 current state : DOWN\nLine protocol current state : DOWN", PortState.OperDown)]
	[InlineData("GigabitEthernet0/0/1 current state : Administratively DOWN\nLine protocol current state : DOWN", PortState.AdminDown)]
	[InlineData("GigabitEthernet0/0/1 current state : ERROR DOWN(auto-recovery)\nLine protocol current state : DOWN", PortState.ErrDisabled)]
	public void Classify_Huawei_ClassifiesEachState(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("huawei"), output, false));
	}

	/// <summary>Verifies that the reply of PAN-OS for an interface the firewall does not have is a missing interface.</summary>
	[Fact]
	public void Classify_PaloAltoMissingInterface_IsNotFound()
	{
		// Act & Assert
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(Profile("paloalto_panos"), "Server error : Interface 'ethernet1/99' not found", false));
	}

	/// <summary>Verifies that a diagnostics-only platform with no state patterns never resolves a state from its output.</summary>
	[Fact]
	public void Classify_PaloAlto_AlwaysUnknown()
	{
		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile("paloalto_panos"), "show interface ethernet1/1\nlink state: up", false));
	}

	/// <summary>Verifies that empty or whitespace-only output never falls through to operationally down.</summary>
	[Theory]
	[InlineData("")]
	[InlineData("   \n  ")]
	public void Classify_EmptyOrWhitespaceOutput_ReturnsUnknown(string output)
	{
		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile("cisco_ios"), output, false));
	}

	/// <summary>
	/// Verifies the profile flag that makes an empty reply mean that the interface is not there: with it set, output with nothing but white space is not found; with it unset, it stays unknown; and a profile that
	/// sets it still classifies a reply that says something by its patterns.
	/// </summary>
	/// <param name="output">The output.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   \n  ")]
	[InlineData("\r\n")]
	public void Classify_EmptyOrWhitespaceOutput_IsNotFoundOnlyWhenTheProfileSaysSo(string output)
	{
		// Arrange
		PortPlatformProfile unset = Profile("cisco_ios");
		PortPlatformProfile set = unset with { EmptyReplyIsNotFound = true };

		// Act & Assert
		Assert.False(unset.EmptyReplyIsNotFound);
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(unset, output, false));
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(set, output, false));
		Assert.Equal(PortState.Up, PortStateClassifier.Classify(set, "GigabitEthernet0/1 is up, line protocol is up", false));
	}

	/// <summary>Verifies that empty output cut at the worker's limit stays unknown whatever the profile says: an output that was cut is not an interface that is not there.</summary>
	[Fact]
	public void Classify_EmptyOutputCutAtTheLimit_IsUnknownEvenWhenTheProfileSaysEmptyIsNotFound()
	{
		// Arrange
		PortPlatformProfile set = Profile("cisco_ios") with { EmptyReplyIsNotFound = true };

		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(set, string.Empty, true));
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(set, "  \n", true));
	}

	/// <summary>Verifies that output cut at the worker's limit is never classified from what is left, even when it looks conclusive.</summary>
	[Fact]
	public void Classify_OutputIncomplete_ReturnsUnknownRegardlessOfContent()
	{
		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile("cisco_ios"), "GigabitEthernet0/1 is up, line protocol is up", true));
	}

	/// <summary>Verifies that an abbreviation the device cannot resolve is never read as a link that is down.</summary>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_asa")]
	[InlineData("cisco_nxos")]
	[InlineData("arista_eos")]
	public void Classify_AmbiguousOrIncompleteName_ReturnsNotFound(string deviceType)
	{
		// Act & Assert
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(Profile(deviceType), "% Ambiguous command:  \"show interfaces T1/0/1\"", false));
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(Profile(deviceType), "% Incomplete command.", false));
	}

	/// <summary>Verifies that the device's full interface name is read from each platform's status output.</summary>
	[Theory]
	[InlineData("cisco_ios", "GigabitEthernet0/1 is up, line protocol is up", "GigabitEthernet0/1")]
	[InlineData("cisco_xe", "TenGigabitEthernet1/0/1 is administratively down, line protocol is down", "TenGigabitEthernet1/0/1")]
	[InlineData("cisco_xr", "GigabitEthernet0/0/0/1 is up, line protocol is up", "GigabitEthernet0/0/0/1")]
	[InlineData("arista_eos", "Ethernet1 is up, line protocol is up (connected)", "Ethernet1")]
	[InlineData("cisco_nxos", "Ethernet1/1 is down (Link not connected)\n admin state is up, Dedicated Interface", "Ethernet1/1")]
	[InlineData("cisco_asa", "Interface GigabitEthernet0/0 \"outside\", is administratively down, line protocol is down", "GigabitEthernet0/0")]
	[InlineData("juniper_junos", "Physical interface: ge-0/0/1, Enabled, Physical link is Up", "ge-0/0/1")]
	[InlineData("huawei", "GigabitEthernet0/0/1 current state : UP\nLine protocol current state : UP", "GigabitEthernet0/0/1")]
	public void ReadDeviceName_StatusOutput_ReturnsTheFullName(string deviceType, string output, string expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.ReadDeviceName(Profile(deviceType), output, false));
	}

	/// <summary>Verifies that no name is read when the platform reports none, the output is cut, or the output is an error.</summary>
	[Theory]
	[InlineData("linux", "2: eth1: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500", false)]
	[InlineData("cisco_ios", "GigabitEthernet0/1 is up, line protocol is up", true)]
	[InlineData("cisco_ios", "% Ambiguous command:  \"show interfaces T1\"", false)]
	[InlineData("cisco_ios", "", false)]
	[InlineData("frr", FrrVtyshCaptures.SHOW_INTERFACE_MISSING, false)]
	[InlineData("frr", FrrVtyshCaptures.SHOW_INTERFACE_UP, true)]
	public void ReadDeviceName_NoReliableName_ReturnsNull(string deviceType, string output, bool incomplete)
	{
		// Act & Assert
		Assert.Null(PortStateClassifier.ReadDeviceName(Profile(deviceType), output, incomplete));
	}

	/// <summary>Verifies that the interface name is read from the header line of each captured FRRouting state.</summary>
	[Theory]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_UP)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN)]
	[InlineData(FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN)]
	public void ReadDeviceName_Frr_ReturnsTheNameOfTheHeaderLine(string output)
	{
		// Act & Assert
		Assert.Equal("eth1", PortStateClassifier.ReadDeviceName(Profile("frr"), output, false));
	}

	/// <summary>Verifies that the interface name is read from the flush-left header of each captured Nokia SR Linux state, never from the indented subinterface lines under it.</summary>
	[Theory]
	[InlineData("up", "ethernet-1/1")]
	[InlineData("upWithSubinterface", "ethernet-1/1")]
	[InlineData("mgmt0", "mgmt0")]
	[InlineData("peerDown", "ethernet-1/1")]
	[InlineData("adminDown", "ethernet-1/9")]
	public void ReadDeviceName_NokiaSrl_ReturnsTheNameOfTheHeaderLine(string state, string expected)
	{
		// Arrange
		string output = state switch
		{
			"up" => SrLinuxCaptures.ShowInterfaceUp,
			"upWithSubinterface" => SrLinuxCaptures.ShowInterfaceUpWithSubinterface,
			"mgmt0" => SrLinuxCaptures.ShowInterfaceMgmt0,
			"peerDown" => SrLinuxCaptures.ShowInterfacePeerDown,
			"adminDown" => SrLinuxCaptures.ShowInterfaceAdminDown,
			_ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
		};

		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.ReadDeviceName(Profile("nokia_srl"), output, false));
	}

	/// <summary>Verifies that no name is read from a Nokia SR Linux port that does not exist, from a rejected command, or from cut output.</summary>
	[Fact]
	public void ReadDeviceName_NokiaSrl_NoHeader_ReturnsNull()
	{
		// Act & Assert
		Assert.Null(PortStateClassifier.ReadDeviceName(Profile("nokia_srl"), SrLinuxCaptures.ShowInterfaceMissing, false));
		Assert.Null(PortStateClassifier.ReadDeviceName(Profile("nokia_srl"), SrLinuxCaptures.ParsingError, false));
		Assert.Null(PortStateClassifier.ReadDeviceName(Profile("nokia_srl"), SrLinuxCaptures.ShowInterfaceUp, true));
	}

	/// <summary>Verifies that text in the output that is not a valid interface name is never returned as one.</summary>
	[Fact]
	public void ReadDeviceName_CapturedTextIsNotAValidName_ReturnsNull()
	{
		// Act & Assert
		Assert.Null(PortStateClassifier.ReadDeviceName(Profile("cisco_ios"), "Gi0/1;reload|x is up, line protocol is up", false));
	}
}
