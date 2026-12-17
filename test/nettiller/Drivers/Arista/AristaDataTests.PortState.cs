// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

public sealed partial class AristaDataTests
{
	/// <summary>
	/// Verifies that the port-state profile of the platform is the profile of the vendor, with fixed literals: the status command, the eight diagnostic commands, the commands that shut a port down and bring it up, the patterns of the states (administratively down, up, down
	/// and disabled by the platform), the patterns of an interface that does not exist, the pattern that finds the name of the port in a reply, and the flags.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsTheProfileOfTheVendor()
	{
		// Act
		PortStateProfile profile = ProfileOfTheDriver();

		// Assert
		Assert.Equal("show interfaces {interface}", profile.StatusCommand);
		Assert.Equal(
			[
				"show interfaces {interface}",
				"show interfaces {interface} description",
				"show interfaces {interface} counters errors",
				"show interfaces {interface} status",
				"show interfaces {interface} phy detail",
				"show interfaces {interface} transceiver detail",
				"show lldp neighbors {interface} detail",
				"show logging | include {interface}",
			],
			profile.DiagnosticCommands);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], profile.NoShutdownCommands);
		Assert.Equal(["is administratively down"], profile.AdminDownPatterns);
		Assert.Equal(["line protocol is up"], profile.OperUpPatterns);
		Assert.Equal(["line protocol is (?:down|notpresent)"], profile.OperDownPatterns);
		Assert.Equal(["err-disabled"], profile.ErrDisabledPatterns);
		Assert.Equal(["Invalid interface", @"%\s*Invalid input detected", @"%\s*(?:Ambiguous|Incomplete) command"], profile.NotFoundPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.Equal(@"^(?<name>\S+) is ", profile.NamePattern);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.False(profile.EmptyReplyIsNotFound);
		Assert.Empty(profile.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies, for each text of the table, which replies the three state patterns and the name pattern of the profile take, case-sensitively as the profile says: the text of a port that is shut down by the operator, a port that is up, a port that is down or not present, a
	/// port that the platform disabled, and the first word of the header of the reply.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="adminDown">Whether the reply says the port is administratively down.</param>
	/// <param name="up">Whether the reply says the line protocol is up.</param>
	/// <param name="down">Whether the reply says the line protocol is down or not present.</param>
	/// <param name="disabled">Whether the reply says the port is err-disabled.</param>
	/// <param name="name">The name that the name pattern finds, or empty when it finds none.</param>
	[Theory]
	[InlineData("Ethernet1 is administratively down, line protocol is down (disabled)", true, false, true, false, "Ethernet1")]
	[InlineData("Ethernet1 is up, line protocol is up (connected)", false, true, false, false, "Ethernet1")]
	[InlineData("Ethernet2 is down, line protocol is down (notconnect)", false, false, true, false, "Ethernet2")]
	[InlineData("Ethernet3 is down, line protocol is notpresent (notpresent)", false, false, true, false, "Ethernet3")]
	[InlineData("Ethernet4 is down, line protocol is down (errdisabled err-disabled)", false, false, true, true, "Ethernet4")]
	[InlineData("Ethernet1 is Administratively Down, Line Protocol Is Up", false, false, false, false, "Ethernet1")]
	[InlineData("Ethernet1 is up, line protocol is up\r\nEthernet2 is down", false, true, false, false, "Ethernet1")]
	[InlineData("Management1 is up, line protocol is up (connected)", false, true, false, false, "Management1")]
	[InlineData("  Ethernet1 is up", false, false, false, false, "")]
	[InlineData("Ethernet1 up", false, false, false, false, "")]
	[InlineData("", false, false, false, false, "")]
	public void PortStateProfile_Patterns_TakeTheTextOfAReplyAsTheProfileSays(string text, bool adminDown, bool up, bool down, bool disabled, string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOfTheDriver();

		// Act
		bool adminDownMatched = Regex.IsMatch(text, profile.AdminDownPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		bool upMatched = Regex.IsMatch(text, profile.OperUpPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		bool downMatched = Regex.IsMatch(text, profile.OperDownPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		bool disabledMatched = Regex.IsMatch(text, profile.ErrDisabledPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		Match header = Regex.Match(text, profile.NamePattern!, RegexOptions.None, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(up, upMatched);
		Assert.Equal(down, downMatched);
		Assert.Equal(disabled, disabledMatched);
		Assert.Equal(name, header.Success ? header.Groups["name"].Value : string.Empty);
	}

	/// <summary>
	/// Verifies, for each text of the table, which replies the three patterns of an interface that does not exist take: the words of the platform for an invalid interface, the invalid-input mark with its marker text, and the ambiguous and incomplete command marks.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="notFound">Whether one of the patterns takes the reply.</param>
	[Theory]
	[InlineData("% Invalid interface name", true)]
	[InlineData("Invalid interface", true)]
	[InlineData("% Invalid input detected at '^' marker.", true)]
	[InlineData("%Invalid input detected", true)]
	[InlineData("%   Invalid input detected", true)]
	[InlineData("% Ambiguous command", true)]
	[InlineData("%Incomplete command", true)]
	[InlineData("%  Incomplete command", true)]
	[InlineData("% Invalid input", false)]
	[InlineData("% Ambiguous", false)]
	[InlineData("% Incomplete", false)]
	[InlineData("invalid interface", false)]
	[InlineData("% invalid input detected", false)]
	[InlineData("Ethernet1 is up", false)]
	[InlineData("", false)]
	public void PortStateProfile_NotFoundPatterns_TakeTheRepliesOfAnInterfaceThatDoesNotExist(string text, bool notFound)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOfTheDriver();

		// Act
		bool matched = profile.NotFoundPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.None, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(notFound, matched);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry, without a commit and without a shared candidate, and a host that did not add the driver, or removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddAristaDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddAristaDriver().RemoveAristaDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("show interfaces {interface}", added.Profile.StatusCommand);
		Assert.False(added.CommitAfter);
		Assert.False(added.SharedCandidate);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package finds one to
	/// replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();

		// Act
		bool found = platform.TryGetExtension("port-state", out PortStateProfile? profile);

		// Assert
		Assert.True(platform.Extensions.ContainsKey("port-state"));
		Assert.Single(platform.Extensions);
		Assert.True(found);
		Assert.Equal("show interfaces {interface}", profile!.StatusCommand);
	}

	/// <summary>
	/// Verifies that a host that adds a port-state profile for the platform while the driver is registered gets a start-up problem and no change, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces the
	/// profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package, it is the one open problem, the options of the container refuse to start with its text, and the profile read from the registry stays the one
	/// of the driver; with the update verb there is no finding and the read profile is the replacement.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile held = ProfileOfTheDriver();
		PortStateProfile replacement = held with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddAristaDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddAristaDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.arista_eos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.arista_eos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
	}
}
