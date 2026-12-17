// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosDataTests
{
	/// <summary>
	/// Verifies the port-state profile of the platform with fixed literals: the status command, the four diagnostic commands, the command that takes an interface down and the one that brings it up, the three patterns of the flag list of <c>ip link</c> (which the Linux platform
	/// holds in the same text), the two texts that tell an interface that does not exist, and that a change needs no explicit allow.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfVyos_HasTheCommandsThePatternsAndNoExplicitAllow()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();

		// Assert
		Assert.Equal("show interfaces ethernet {interface}", profile.StatusCommand);
		Assert.Equal(["show interfaces ethernet {interface}", "show interfaces ethernet {interface} physical", "show lldp neighbors interface {interface}", "show log | match {interface}"], profile.DiagnosticCommands);
		Assert.Equal(["set interfaces ethernet {interface} disable"], profile.ShutdownCommands);
		Assert.Equal(["delete interfaces ethernet {interface} disable"], profile.NoShutdownCommands);
		Assert.Equal([LINK_ADMIN_DOWN], profile.AdminDownPatterns);
		Assert.Equal([LINK_OPER_UP], profile.OperUpPatterns);
		Assert.Equal([LINK_OPER_DOWN], profile.OperDownPatterns);
		Assert.Equal(["does not exist", "Cannot find device"], profile.NotFoundPatterns);
		Assert.False(profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies that the three flag-list patterns of the package are the same text as the ones that the Linux platform holds for the same kernel output: the copy of the package changes together with the copy of the Linux package or a test of the profiles fails there.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfVyos_HoldsTheSamePatternTextAsTheLinuxPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddVyosDriver());
		PortStateProfile vyos = ProfileOf();

		// Act
		PortStateProfile? linux = registry.GetPortStateProfile("linux")?.Profile;

		// Assert
		Assert.NotNull(linux);
		Assert.Equal(linux.AdminDownPatterns, vyos.AdminDownPatterns);
		Assert.Equal(linux.OperUpPatterns, vyos.OperUpPatterns);
		Assert.Equal(linux.OperDownPatterns, vyos.OperDownPatterns);
	}

	/// <summary>
	/// Verifies, for each flag list that <c>show interfaces ethernet</c> prints, which of the three patterns of the profile take it: an interface without the <c>UP</c> flag is administratively down, one with <c>UP</c> and <c>LOWER_UP</c> is up, and one with <c>UP</c> and without
	/// <c>LOWER_UP</c> has no carrier; a flag that only starts like another (<c>UPLINK</c>, <c>LOWER_UPPER</c>, <c>LOWER</c>) is not that flag, a line without the number prefix is read the same, and a text that is no flag list is none of the three.
	/// </summary>
	/// <param name="line">The first line of the reply.</param>
	/// <param name="adminDown">Whether the pattern of the administratively down state takes it.</param>
	/// <param name="operUp">Whether the pattern of the up state takes it.</param>
	/// <param name="operDown">Whether the pattern of the state without carrier takes it.</param>
	[Theory]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc fq_codel state UP", false, true, false)]
	[InlineData("eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500", false, true, false)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST> mtu 1500 qdisc noop state DOWN", true, false, false)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP> mtu 1500 qdisc fq_codel state DOWN", false, false, true)]
	[InlineData("2: eth0: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc fq_codel state DOWN", false, false, true)]
	[InlineData("2: eth0: <UP,BROADCAST,MULTICAST> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UPLINK> mtu 1500", true, false, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,U> mtu 1500", true, false, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_UPPER> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOW> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <>", true, false, false)]
	[InlineData("3: eth1: <LOWER_UP>", true, true, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_UP,DYNAMIC> mtu 1500", false, true, false)]
	[InlineData("Interface \"eth9\" does not exist!", false, false, false)]
	[InlineData("", false, false, false)]
	[InlineData("2: eth0 <BROADCAST,UP,LOWER_UP>", false, false, false)]
	public void PortStateProfile_PatternsOfVyos_ClassifyTheFlagListOfTheInterface(string line, bool adminDown, bool operUp, bool operDown)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		PortStateProfile profile = ProfileOf();

		// Act
		bool adminDownMatched = Regex.IsMatch(line, profile.AdminDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operUpMatched = Regex.IsMatch(line, profile.OperUpPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operDownMatched = Regex.IsMatch(line, profile.OperDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(operUp, operUpMatched);
		Assert.Equal(operDown, operDownMatched);
	}

	/// <summary>
	/// Verifies, for each reply, whether one of the two texts of the profile tells that the interface is not there: the sentence of the kernel and the sentence of the CLI, and never the flag list or another text.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="notFound">Whether one pattern takes it.</param>
	[Theory]
	[InlineData("Interface \"eth9\" does not exist!", true)]
	[InlineData("Device \"eth9\" does not exist.", true)]
	[InlineData("Cannot find device \"eth9\"", true)]
	[InlineData("show interfaces ethernet eth9\r\nCannot find device \"eth9\"\r\nadmin@n1:~$ ", true)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500", false)]
	[InlineData("LLDP is not configured", false)]
	[InlineData("can't find device", false)]
	[InlineData("cannot find device", false)]
	[InlineData("", false)]
	public void PortStateProfile_NotFoundPatternsOfVyos_TakeTheTwoTextsOnly(string text, bool notFound)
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
	/// Verifies that the profile is one instance that the description of the platform holds as its port-state entry, that it validates clean, that a host reads it from the registry under all three keys only while the driver is registered, that a change on the platform needs a
	/// commit and the candidate is the one of the session, and that the registry does not hold it for a host that did not add the driver or removed it again.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfVyos_IsTheEntryOfTheDescriptionAndInTheRegistryOfAHostThatAddedTheDriverOnly()
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry without = RegistryOf(null);
		DeviceDriverRegistry removed = RegistryOf(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Act
		ResolvedPortStateProfile?[] held = [.. _threeKeys.Select(key => with.GetPortStateProfile(key))];

		// Assert
		Assert.All(held, static profile => Assert.NotNull(profile));
		Assert.All(held, static profile => Assert.Same(VyosPortStateProfile.Value, profile!.Profile));
		Assert.True(VyosPlatform.Descriptor.TryGetExtension("port-state", out PortStateProfile? entry));
		Assert.Same(VyosPortStateProfile.Value, entry);
		Assert.All(_threeKeys, key => Assert.Null(without.GetPortStateProfile(key)));
		Assert.All(_threeKeys, key => Assert.Null(removed.GetPortStateProfile(key)));
		List<PlatformViolation> violations = [];
		VyosPortStateProfile.Value.Validate("port-state", violations);
		Assert.Empty(violations);
		Assert.All(held, static profile => Assert.True(profile!.CommitAfter));
		Assert.All(held, static profile => Assert.False(profile!.SharedCandidate));
	}
}
