// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

public sealed partial class FrrDataTests
{
	/// <summary>
	/// Verifies the port-state profile of the platform with fixed literals: the status command, the one diagnostic, the commands that take an interface down and bring it up, the patterns of the three states, the four texts that tell an interface or a command that is not there, the
	/// pattern that reads the name of the port and the pattern of the management interface.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_HasTheCommandsThePatternsAndTheManagementInterface()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();

		// Assert
		Assert.Equal("show interface {interface}", profile.StatusCommand);
		Assert.Equal(["show interface {interface}"], profile.DiagnosticCommands);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], profile.NoShutdownCommands);
		Assert.Equal([@"^Interface \S+ is down\b"], profile.AdminDownPatterns);
		Assert.Equal(["line protocol is up"], profile.OperUpPatterns);
		Assert.Equal(["line protocol is down"], profile.OperDownPatterns);
		Assert.Equal([@"%\s*Can't find interface", @"%\s*Unknown command", @"%\s*Command incomplete", @"%\s*(?:Ambiguous|Incomplete) command"], profile.NotFoundPatterns);
		Assert.Equal(@"^Interface (?<name>\S+) is ", profile.NamePattern);
		Assert.Equal([@"^eth0(?:\.\d+)?$"], profile.ManagementInterfacePatterns);
		Assert.False(profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies the text of the pattern for an ambiguous or incomplete command, which the profile of the package keeps as a copy of its own: it is pinned as a literal here, and the Cisco package pins the same literal for its own copy.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_HoldsTheAmbiguousCommandText()
	{
		// Arrange
		PortStateProfile frr = ProfileOf();

		// Assert
		Assert.Equal(AMBIGUOUS_COMMAND, frr.NotFoundPatterns[^1]);
	}

	/// <summary>
	/// Verifies, for each first line of the reply to <c>show interface</c>, which of the three state patterns of the profile take it: an interface that an operator shut down is administratively down (and FRR never prints the word), one that is up with a peer is up, one that is up
	/// without a peer is down at the line protocol only, and a line that is none of them is none of the three. The administrative pattern is anchored to the header, so the line of a port whose peer is gone never matches it.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="adminDown">Whether the pattern of the administratively down state takes it.</param>
	/// <param name="operUp">Whether the pattern of the up state takes it.</param>
	/// <param name="operDown">Whether the pattern of the state without a peer takes it.</param>
	[Theory]
	[InlineData("Interface eth1 is up, line protocol is up", false, true, false)]
	[InlineData("Interface eth1 is up, line protocol is down", false, false, true)]
	[InlineData("Interface eth1 is down", true, false, false)]
	[InlineData("Interface eth1 is down, line protocol is down", true, false, true)]
	[InlineData("Interface eth1 is downlink", false, false, false)]
	[InlineData("Interface eth1.100 is down", true, false, false)]
	[InlineData("  Interface eth1 is down", false, false, false)]
	[InlineData("interface eth1 is down", false, false, false)]
	[InlineData("Interface  eth1 is down", false, false, false)]
	[InlineData("Interface eth1 is up, line protocol is up\n  vrf: default\nInterface eth2 is down", true, true, false)]
	[InlineData("Interface eth1 is up, line protocol is Up", false, false, false)]
	[InlineData("% Can't find interface eth9", false, false, false)]
	[InlineData("", false, false, false)]
	public void PortStateProfile_PatternsOfFrr_ClassifyTheHeaderLineOfShowInterface(string text, bool adminDown, bool operUp, bool operDown)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOf();

		// Act
		bool adminDownMatched = Regex.IsMatch(text, profile.AdminDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operUpMatched = Regex.IsMatch(text, profile.OperUpPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operDownMatched = Regex.IsMatch(text, profile.OperDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(operUp, operUpMatched);
		Assert.Equal(operDown, operDownMatched);
	}

	/// <summary>
	/// Verifies, for each reply, whether one of the four texts of the profile tells that the interface or the command is not there: the missing interface, the unknown command (the plural <c>show interfaces</c>), the incomplete command and the ambiguous command, with any blanks after
	/// the percent sign, and never the ordinary header line, a note, or a text of another letter case.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="notFound">Whether one pattern takes it.</param>
	[Theory]
	[InlineData("% Can't find interface eth9", true)]
	[InlineData("%Can't find interface eth9", true)]
	[InlineData("%   Can't find interface eth9", true)]
	[InlineData("% Unknown command: show interfaces eth1", true)]
	[InlineData("% Command incomplete: show interface", true)]
	[InlineData("% Ambiguous command: show int", true)]
	[InlineData("% Incomplete command", true)]
	[InlineData("show interface eth9\r\n% Can't find interface eth9\r\nn1# ", true)]
	[InlineData("Interface eth1 is up, line protocol is up", false)]
	[InlineData("% Configuration applied with notes:", false)]
	[InlineData("Can't find interface eth9", false)]
	[InlineData("% can't find interface eth9", false)]
	[InlineData("% unknown command", false)]
	[InlineData("", false)]
	public void PortStateProfile_NotFoundPatternsOfFrr_TakeTheFourTextsOnly(string text, bool notFound)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOf();

		// Act
		bool matched = profile.NotFoundPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(notFound, matched);
	}

	/// <summary>
	/// Verifies, for each header line, what the name pattern reads: the interface name that follows the word <c>Interface</c> up to the blank before <c>is</c>, with a subinterface suffix kept, and nothing from a line that does not start with the word, has a blank before it or has no
	/// <c>is</c> after the name.
	/// </summary>
	/// <param name="text">The first line of the reply.</param>
	/// <param name="name">The name that is read, or <see langword="null"/> when the pattern takes nothing.</param>
	[Theory]
	[InlineData("Interface eth1 is up, line protocol is up", "eth1")]
	[InlineData("Interface eth0.100 is down", "eth0.100")]
	[InlineData("Interface lo is up, line protocol is up", "lo")]
	[InlineData("Interface eth1 is ", "eth1")]
	[InlineData("show interface eth1\nInterface eth1 is up, line protocol is up", "eth1")]
	[InlineData(" Interface eth1 is up", null)]
	[InlineData("interface eth1 is up", null)]
	[InlineData("Interface eth1", null)]
	[InlineData("Interface  eth1 is up", null)]
	[InlineData("% Can't find interface eth9", null)]
	[InlineData("", null)]
	public void PortStateProfile_NamePatternOfFrr_ReadsTheNameOfTheInterfaceFromTheHeader(string text, string? name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOf();

		// Act
		Match match = Regex.Match(text, profile.NamePattern!, RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(name is not null, match.Success);
		Assert.Equal(name ?? string.Empty, match.Success ? match.Groups["name"].Value : string.Empty);
	}

	/// <summary>
	/// Verifies, for each interface name, whether the pattern of the management interface protects it: <c>eth0</c>, which is the management interface of a containerlab node and the path of the SSH session, with or without a subinterface suffix of digits, and never another port, a
	/// name that merely contains it, a suffix that is not a number, an empty suffix or another letter case.
	/// </summary>
	/// <param name="name">The interface name.</param>
	/// <param name="isManagement">Whether the pattern takes it.</param>
	[Theory]
	[InlineData("eth0", true)]
	[InlineData("eth0.1", true)]
	[InlineData("eth0.100", true)]
	[InlineData("eth1", false)]
	[InlineData("eth10", false)]
	[InlineData("eth01", false)]
	[InlineData("xeth0", false)]
	[InlineData("eth0x", false)]
	[InlineData("eth0.", false)]
	[InlineData("eth0.x", false)]
	[InlineData("eth0.1x", false)]
	[InlineData("eth0.1.2", false)]
	[InlineData("Eth0", false)]
	[InlineData("ETH0", false)]
	[InlineData("mgmt0", false)]
	[InlineData("lo", false)]
	[InlineData("", false)]
	public void PortStateProfile_ManagementPatternOfFrr_ProtectsTheFirstEthernetPortOnly(string name, bool isManagement)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		PortStateProfile profile = ProfileOf();

		// Act
		bool matched = profile.ManagementInterfacePatterns.Any(pattern => Regex.IsMatch(name, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(isManagement, matched);
	}

	/// <summary>
	/// Verifies that the profile is one instance that the description of the platform holds as its port-state entry, that it validates clean, that a host reads it from the registry only while the driver is registered, and that the registry does not hold it for a host that did not add
	/// the driver or removed it again.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_IsTheEntryOfTheDescriptionAndInTheRegistryOfAHostThatAddedTheDriverOnly()
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFrrDriver());
		DeviceDriverRegistry without = RegistryOf(null);
		DeviceDriverRegistry removed = RegistryOf(static drivers => drivers.AddFrrDriver().RemoveFrrDriver());

		// Act
		ResolvedPortStateProfile? held = with.GetPortStateProfile(KEY);

		// Assert
		Assert.NotNull(held);
		Assert.Same(FrrPortStateProfile.Value, held.Profile);
		Assert.True(FrrPlatform.Descriptor.TryGetExtension("port-state", out PortStateProfile? entry));
		Assert.Same(FrrPortStateProfile.Value, entry);
		Assert.Null(without.GetPortStateProfile(KEY));
		Assert.Null(removed.GetPortStateProfile(KEY));
		List<PlatformViolation> violations = [];
		FrrPortStateProfile.Value.Validate("port-state", violations);
		Assert.Empty(violations);
		Assert.False(held.CommitAfter);
	}

	/// <summary>
	/// Verifies that the registry of a host that added the driver knows the profile under no other key: the alias list of the platform is empty, so the profile is read for <c>frr</c> only.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_IsKnownUnderTheKeyOfThePlatformOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Act
		string[] withProfile = [.. registry.DeviceTypes.Where(type => registry.GetPortStateProfile(type) is { } registration && registration.Profile == FrrPortStateProfile.Value).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["frr"], withProfile);
	}
}
