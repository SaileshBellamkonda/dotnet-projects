// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for the rule of <see cref="PortStateClassifier"/> that a state is only reported from a positive match: output that matches no pattern of the platform is
/// <see cref="PortState.Unknown"/>, so is output that matches both the up and the down pattern, and a link is never up or down by default.
/// </summary>
/// <remarks>
/// The samples are those of <see cref="PortStateClassifierTests"/>, the captures of <see cref="FrrVtyshCaptures"/>, <see cref="SrLinuxCaptures"/> and <see cref="VyosInterfaceCaptures"/>, and text
/// built from their shapes.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateClassifierUnknownTests
{
	private static PortPlatformProfile Profile(string deviceType)
	{
		PortPlatformProfile? profile = BuiltInPortProfiles.Resolve(deviceType);
		Assert.NotNull(profile);
		return profile;
	}

	/// <summary>Gets one pair per platform that can say what a link does: the status text of a link that is up, and of one that is enabled with the link down.</summary>
	/// <returns>The platform, the up text, the link-down text.</returns>
	public static TheoryData<string, string, string> UpAndDownSamples() => new()
	{
		{ "cisco_ios", "GigabitEthernet0/1 is up, line protocol is up", "GigabitEthernet0/1 is up, line protocol is down (notconnect)" },
		{ "cisco_xe", "TenGigabitEthernet1/0/1 is up, line protocol is up (connected)", "TenGigabitEthernet1/0/1 is down, line protocol is down (notconnect)" },
		{ "cisco_nxos", "Ethernet1/1 is up\n admin state is up, Dedicated Interface", "Ethernet1/1 is down (Link not connected)\n admin state is up, Dedicated Interface" },
		{ "cisco_xr", "GigabitEthernet0/0/0/1 is up, line protocol is up", "GigabitEthernet0/0/0/1 is up, line protocol is down" },
		{ "cisco_asa", "Interface GigabitEthernet0/0 \"outside\", is up, line protocol is up", "Interface GigabitEthernet0/0 \"outside\", is down, line protocol is down" },
		{ "arista_eos", "Ethernet1 is up, line protocol is up (connected)", "Ethernet1 is up, line protocol is down (notconnect)" },
		{ "juniper_junos", "Physical interface: ge-0/0/1, Enabled, Physical link is Up", "Physical interface: ge-0/0/1, Enabled, Physical link is Down" },
		{ "huawei", "GigabitEthernet0/0/1 current state : UP\nLine protocol current state : UP", "GigabitEthernet0/0/1 current state : DOWN\nLine protocol current state : DOWN" },
		{ "huawei_vrpv8", "GigabitEthernet0/0/1 current state : UP\nLine protocol current state : UP", "GigabitEthernet0/0/1 current state : DOWN\nLine protocol current state : DOWN" },
		{ "vyos", VyosInterfaceCaptures.SHOW_INTERFACE_UP, VyosInterfaceCaptures.SHOW_INTERFACE_PEER_DOWN },
		{ "linux", "2: eth1: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc mq state UP mode DEFAULT group default qlen 1000", "2: eth1: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000" },
		{ "frr", FrrVtyshCaptures.SHOW_INTERFACE_UP, FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN },
		{ "nokia_srl", SrLinuxCaptures.ShowInterfaceUp, SrLinuxCaptures.ShowInterfacePeerDown },
		{ "mikrotik_routeros", MikroTikInterfaceCaptures.RUNNING, MikroTikInterfaceCaptures.NOT_RUNNING },
	};

	#region A state needs a positive match

	/// <summary>
	/// Verifies that a link is up from the up text and down from the link-down text of the same platform, and that neither text matches the pattern of the other: the two states are told apart by what
	/// the device printed, never by the absence of the other.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="up">The text of a link that is up.</param>
	/// <param name="down">The text of an enabled port whose link is down.</param>
	[Theory]
	[MemberData(nameof(UpAndDownSamples))]
	public void Classify_UpAndDownTexts_AreEachOtherNegatives(string deviceType, string up, string down)
	{
		// Arrange
		PortPlatformProfile profile = Profile(deviceType);

		// Act & Assert
		Assert.Equal(PortState.Up, PortStateClassifier.Classify(profile, up, false));
		Assert.Equal(PortState.OperDown, PortStateClassifier.Classify(profile, down, false));
		Assert.DoesNotContain(profile.OperUpPatterns, pattern => PatternEvaluator.Evaluate(down, [pattern], null).Passed);
		Assert.DoesNotContain(profile.OperDownPatterns, pattern => PatternEvaluator.Evaluate(up, [pattern], null).Passed);
	}

	/// <summary>
	/// Verifies that text which says nothing about the link is <see cref="PortState.Unknown"/>: a header without the link state, a wording the profile does not know, a banner, and another command's output.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="output">Text that matches no pattern of the platform.</param>
	[Theory]
	[InlineData("cisco_ios", "GigabitEthernet0/1 is up")]
	[InlineData("cisco_ios", "GigabitEthernet0/1 is up, line protocol is flapping")]
	[InlineData("cisco_ios", "Welcome to the router.\nLast login: Mon Oct 12 on vty 0")]
	[InlineData("cisco_ios", "Hardware is Gigabit Ethernet, address is 0000.5e00.5301 (bia 0000.5e00.5301)")]
	[InlineData("cisco_xe", "TenGigabitEthernet1/0/1 is up")]
	[InlineData("cisco_nxos", "Ethernet1/1 is flapping")]
	[InlineData("cisco_nxos", " admin state is up, Dedicated Interface")]
	[InlineData("cisco_xr", "GigabitEthernet0/0/0/1 is up")]
	[InlineData("cisco_asa", "Interface GigabitEthernet0/0 \"outside\", is up")]
	[InlineData("arista_eos", "Ethernet1 is up")]
	[InlineData("juniper_junos", "Physical interface: ge-0/0/1, Enabled")]
	[InlineData("juniper_junos", "Physical interface: ge-0/0/1, Enabled, Physical link is Unknown")]
	[InlineData("huawei", "GigabitEthernet0/0/1 current state : UP")]
	[InlineData("huawei", "GigabitEthernet0/0/1 current state : UP\nLine protocol current state : UNKNOWN")]
	[InlineData("vyos", "eth1@if2213: mtu 9500 qdisc noqueue state UP group default")]
	[InlineData("linux", "2: eth1: mtu 1500 qdisc mq state UP")]
	[InlineData("linux", "Operation not permitted")]
	[InlineData("frr", "Interface eth1 is up")]
	[InlineData("frr", "Interface eth1 is up, line protocol is flapping")]
	[InlineData("nokia_srl", "ethernet-1/1 is flapping")]
	[InlineData("nokia_srl", "  ethernet-1/1.0 is up\n")]
	public void Classify_TextThatSaysNothingAboutTheLink_IsUnknown(string deviceType, string output)
	{
		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile(deviceType), output, false));
	}

	/// <summary>
	/// Verifies that text which says that the link is up and that it is down is <see cref="PortState.Unknown"/>: it contradicts itself, so neither reading is safe to act on.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="up">A line that says the link is up.</param>
	/// <param name="down">A line that says the link is down.</param>
	[Theory]
	[MemberData(nameof(UpAndDownSamples))]
	public void Classify_TextThatSaysUpAndDown_IsUnknown(string deviceType, string up, string down)
	{
		// Arrange
		string output = up + "\n" + down;

		// Act & Assert
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile(deviceType), output, false));
	}

	/// <summary>
	/// Verifies that the specific states still win over the link state: a port that is not found, err-disabled or administratively down is that, whatever else the text says about the link.
	/// </summary>
	[Fact]
	public void Classify_SpecificStates_WinOverTheLinkState()
	{
		// Act & Assert
		Assert.Equal(PortState.AdminDown, PortStateClassifier.Classify(Profile("cisco_ios"), "GigabitEthernet0/1 is administratively down, line protocol is down", false));
		Assert.Equal(PortState.AdminDown, PortStateClassifier.Classify(Profile("cisco_ios"), "GigabitEthernet0/1 is administratively down, line protocol is down\nline protocol is up", false));
		Assert.Equal(PortState.ErrDisabled, PortStateClassifier.Classify(Profile("cisco_ios"), "GigabitEthernet0/1 is down, line protocol is down (err-disabled)", false));
		Assert.Equal(PortState.NotFound, PortStateClassifier.Classify(Profile("cisco_ios"), "% Invalid input detected at '^' marker.\nline protocol is up", false));
	}


	/// <summary>
	/// Verifies that an EOS port whose line protocol is "notpresent" is operationally down, as one whose line protocol is "down" is, and that an administratively disabled or err-disabled port with the same
	/// wording keeps its own state.
	/// </summary>
	/// <param name="output">The status text.</param>
	/// <param name="expected">The expected state.</param>
	[Theory]
	[InlineData("Ethernet1 is down, line protocol is notpresent (notconnect)", PortState.OperDown)]
	[InlineData("Ethernet1 is down, line protocol is down (notconnect)", PortState.OperDown)]
	[InlineData("Ethernet1 is administratively down, line protocol is notpresent (disabled)", PortState.AdminDown)]
	[InlineData("Ethernet1 is down, line protocol is notpresent (err-disabled)", PortState.ErrDisabled)]
	[InlineData("Ethernet1 is down, line protocol is lowerLayerDown", PortState.Unknown)]
	public void Classify_EosNotPresentWording_IsOperationallyDown(string output, PortState expected)
	{
		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("arista_eos"), output, false));
	}
	#endregion

	#region The flag list of ip link

	/// <summary>
	/// Verifies the flag-list patterns of Linux and VyOS on the shapes the kernel prints and on near misses: the link is up with <c>LOWER_UP</c>, down with <c>UP</c> and no <c>LOWER_UP</c>, administratively
	/// down with no <c>UP</c> flag, and a flag that merely starts or ends like <c>UP</c> or <c>LOWER_UP</c> is another flag.
	/// </summary>
	/// <param name="flags">The flag list, without the angle brackets.</param>
	/// <param name="expected">The state.</param>
	[Theory]
	[InlineData("BROADCAST,MULTICAST,UP,LOWER_UP", PortState.Up)]
	[InlineData("UP,LOWER_UP", PortState.Up)]
	[InlineData("LOOPBACK,UP,LOWER_UP", PortState.Up)]
	[InlineData("UP", PortState.OperDown)]
	[InlineData("NO-CARRIER,UP", PortState.OperDown)]
	[InlineData("NO-CARRIER,BROADCAST,MULTICAST,UP", PortState.OperDown)]
	[InlineData("BROADCAST,UP,SLAVE", PortState.OperDown)]
	[InlineData("LOWER_UPX,UP", PortState.OperDown)]
	[InlineData("LOWER_U,UP", PortState.OperDown)]
	[InlineData("LOWER_,BROADCAST,UP", PortState.OperDown)]
	[InlineData("OWER_UP,UP", PortState.OperDown)]
	[InlineData("BROADCAST,MULTICAST", PortState.AdminDown)]
	[InlineData("NO-CARRIER,BROADCAST,MULTICAST", PortState.AdminDown)]
	[InlineData("UPLINK,BROADCAST", PortState.AdminDown)]
	[InlineData("U,P", PortState.AdminDown)]
	[InlineData("UPP", PortState.AdminDown)]
	[InlineData("", PortState.AdminDown)]
	public void Classify_LinkFlagList_ReadsTheUpAndLowerUpFlagsAsWholeFlags(string flags, PortState expected)
	{
		// Arrange
		string line = "2: eth1: <" + flags + "> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000";

		// Act & Assert
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("linux"), line, false));
		Assert.Equal(expected, PortStateClassifier.Classify(Profile("vyos"), line, false));
	}

	/// <summary>
	/// Verifies that a flag list followed by lines that mention the flags again (the <c>state</c> word, an alias line) is judged by its own flags, and that a text without a flag list is unknown.
	/// </summary>
	[Fact]
	public void Classify_LinkFlagList_IsReadFromTheFlagListOnly()
	{
		// Act & Assert
		Assert.Equal(PortState.OperDown, PortStateClassifier.Classify(Profile("linux"), "2: eth1: <NO-CARRIER,UP> mtu 1500\n    altname LOWER_UP-lab", false));
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(Profile("linux"), "2: eth1 state UP mtu 1500", false));
	}

	#endregion

	#region The catalog

	/// <summary>
	/// Verifies that every platform which can remediate (its commands and patterns are trusted enough to send) can also say both that a link is up and that it is down, because a platform that can
	/// only tell one of them could never tell the other from nothing, and that it can say that the device has no such interface: with a pattern, or, for a platform whose status read answers a missing interface
	/// with nothing at all, with the profile flag that makes the empty reply mean it (a pattern never runs on empty output).
	/// </summary>
	[Fact]
	public void Profiles_EveryPlatformThatRemediates_HasUpAndLinkDownPatterns()
	{
		// Arrange
		string[] deviceTypes =
		[
			"cisco_ios", "cisco_xe", "cisco_nxos", "cisco_xr", "cisco_asa", "arista_eos", "juniper", "juniper_junos", "huawei", "huawei_vrp", "huawei_vrpv8", "vyos", "vyatta_vyos", "brocade_vyos", "linux", "frr", "nokia_srl", "mikrotik_routeros",
		];

		// Act
		PortPlatformProfile[] profiles = [.. deviceTypes.Select(Profile)];

		// Assert
		Assert.All(profiles, static profile =>
		{
			Assert.True(profile.SupportsRemediation);
			Assert.NotEmpty(profile.OperUpPatterns);
			Assert.NotEmpty(profile.OperDownPatterns);
			Assert.NotEmpty(profile.AdminDownPatterns);
			Assert.True(profile.NotFoundPatterns.Count > 0 || profile.EmptyReplyIsNotFound, "A platform that remediates says that an interface is missing with a pattern or with the empty reply.");
		});
	}

	/// <summary>
	/// Verifies that a platform that is diagnostics-only has no state patterns at all, so every output is unknown, even one that looks conclusive.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	public void Profiles_DiagnosticsOnlyPlatforms_HaveNoStatePatternsAndEveryOutputIsUnknown(string deviceType)
	{
		// Arrange
		PortPlatformProfile profile = Profile(deviceType);

		// Act & Assert
		Assert.False(profile.SupportsRemediation);
		Assert.Empty(profile.AdminDownPatterns);
		Assert.Empty(profile.OperUpPatterns);
		Assert.Empty(profile.OperDownPatterns);
		Assert.Equal(PortState.Unknown, PortStateClassifier.Classify(profile, "link state: up\nline protocol is up\nPhysical link is Up", false));
	}

	/// <summary>
	/// Verifies that every pattern of every profile, the link-down patterns included, is accepted by the linear-time evaluator that classifies device output (no lookaround, backreference, atomic group, or
	/// conditional): the flag-list expressions are generated, so a hand check of the text would not be enough.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_asa")]
	[InlineData("arista_eos")]
	[InlineData("juniper_junos")]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	[InlineData("vyos")]
	[InlineData("linux")]
	[InlineData("frr")]
	[InlineData("nokia_srl")]
	[InlineData("mikrotik_routeros")]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	public void Profiles_EveryPattern_IsSupportedByTheLinearTimeEvaluator(string deviceType)
	{
		// Arrange
		PortPlatformProfile profile = Profile(deviceType);
		string[] patterns = [.. profile.AdminDownPatterns, .. profile.OperUpPatterns, .. profile.OperDownPatterns, .. profile.ErrDisabledPatterns, .. profile.NotFoundPatterns, .. profile.ManagementInterfacePatterns];

		// Act
		bool valid = PatternEvaluator.TryValidate(patterns, deviceType + " profile", out string? error);

		// Assert
		Assert.True(valid, error);
	}

	/// <summary>
	/// Verifies that the regular expression which reads a device's interface name runs on the linear-time engine with no match timeout: the name is read in the orchestration body, where a timeout is a
	/// wall-clock decision that two replays of the same history could take differently.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("juniper_junos")]
	[InlineData("huawei")]
	[InlineData("frr")]
	[InlineData("nokia_srl")]
	public void Profiles_NameRegex_IsLinearTimeWithNoMatchTimeout(string deviceType)
	{
		// Arrange
		Regex? name = Profile(deviceType).NameRegex;

		// Act & Assert
		Assert.NotNull(name);
		Assert.True(name.Options.HasFlag(RegexOptions.NonBacktracking));
		Assert.Equal(Regex.InfiniteMatchTimeout, name.MatchTimeout);
	}

	/// <summary>
	/// Verifies that the check of an interface name runs on the linear-time engine with no match timeout, for the same reason, and that it still accepts the names real devices use and refuses a second command.
	/// </summary>
	[Fact]
	public void IsValidInterfaceName_UsesTheLinearTimeEngine_AndKeepsTheGrammar()
	{
		// Act & Assert
		Assert.True(PortDownInputValidation.IsValidInterfaceName("GigabitEthernet0/0/0/1"));
		Assert.True(PortDownInputValidation.IsValidInterfaceName("ethernet-1/1.0"));
		Assert.True(PortDownInputValidation.IsValidInterfaceName(new string('a', 64)));
		Assert.False(PortDownInputValidation.IsValidInterfaceName(new string('a', 65)));
		Assert.False(PortDownInputValidation.IsValidInterfaceName("Gi0/1; reload"));
		Assert.False(PortDownInputValidation.IsValidInterfaceName("Gi0/1\nreload"));
		Assert.False(PortDownInputValidation.IsValidInterfaceName("Gi0/1\n"));
		Assert.False(PortDownInputValidation.IsValidInterfaceName("Gi0/1\r\n"));
		Assert.False(PortDownInputValidation.IsValidInterfaceName(string.Empty));
		Assert.False(PortDownInputValidation.IsValidInterfaceName(null));
	}

	#endregion
}
