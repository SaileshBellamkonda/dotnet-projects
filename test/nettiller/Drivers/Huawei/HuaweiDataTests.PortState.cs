// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public sealed partial class HuaweiDataTests
{
	/// <summary>
	/// Verifies that the port-state profile of the platforms is the one profile of the vendor, with fixed literals: the status command, the diagnostic commands, the commands that shut a port down and bring it up, the patterns of the states (administratively down, up, down and
	/// disabled by the platform), the patterns of an interface that does not exist, and the pattern that finds the name of the port in a reply.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void PortStateProfile_OfTheDrivers_IsTheProfileOfTheVendor(string key)
	{
		// Act
		PortStateProfile profile = ProfileOf(key);

		// Assert
		Assert.Equal("display interface {interface}", profile.StatusCommand);
		Assert.Equal(
			[
				"display interface {interface}",
				"display interface description {interface}",
				"display transceiver interface {interface} verbose",
				"display poe power-state interface {interface}",
				"display lldp neighbor interface {interface}",
				"display logbuffer | include {interface}",
			],
			profile.DiagnosticCommands);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "undo shutdown"], profile.NoShutdownCommands);
		Assert.Equal([@"current state\s*:\s*Administratively\s*DOWN"], profile.AdminDownPatterns);
		Assert.Equal([@"Line protocol current state\s*:\s*UP"], profile.OperUpPatterns);
		Assert.Equal([@"Line protocol current state\s*:\s*DOWN"], profile.OperDownPatterns);
		Assert.Equal([@"current state\s*:\s*ERROR DOWN"], profile.ErrDisabledPatterns);
		Assert.Equal(["Wrong parameter found", "Unrecognized command found"], profile.NotFoundPatterns);
		Assert.Equal(@"^(?<name>\S+) current state\s*:", profile.NamePattern);
		Assert.False(profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies that the two platforms hold the very same profile object, not two equal copies: the description of VRPv8 is derived from the description of VRP, which holds the profile.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheTwoPlatforms_IsOneInstance()
	{
		// Act
		PortStateProfile vrp = ProfileOf(VRP);
		PortStateProfile vrpv8 = ProfileOf(VRPV8);

		// Assert
		Assert.Same(vrp, vrpv8);
		Assert.Same(vrp, HuaweiPortStateProfile.Value);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platforms comes with the drivers: a host that added a driver reads the profile of its platform from the registry, with the commit that VRPv8 needs derived from its commit model and not asked of the platform of VRP, and a
	/// host that did not add the drivers, or removed them again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDrivers_IsInTheRegistryOfAHostThatAddedThemAndOnlyThere()
	{
		// Act
		DeviceDriverRegistry added = RegistryOf(static drivers => drivers.AddHuaweiDrivers());
		DeviceDriverRegistry never = RegistryOf(null);
		DeviceDriverRegistry removed = RegistryOf(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers());
		ResolvedPortStateProfile? vrp = added.GetPortStateProfile(VRP);
		ResolvedPortStateProfile? alias = added.GetPortStateProfile(ALIAS);
		ResolvedPortStateProfile? vrpv8 = added.GetPortStateProfile(VRPV8);

		// Assert
		Assert.NotNull(vrp);
		Assert.NotNull(alias);
		Assert.NotNull(vrpv8);
		Assert.Same(vrp.Profile, alias.Profile);
		Assert.Same(vrp.Profile, vrpv8.Profile);
		Assert.False(vrp.CommitAfter);
		Assert.True(vrpv8.CommitAfter);
		Assert.False(vrp.SharedCandidate);
		Assert.False(vrpv8.SharedCandidate);
		Assert.Null(never.GetPortStateProfile(VRP));
		Assert.Null(never.GetPortStateProfile(VRPV8));
		Assert.Null(removed.GetPortStateProfile(VRP));
		Assert.Null(removed.GetPortStateProfile(VRPV8));
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platforms and not an attachment of the verbs: each description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package finds
	/// one to replace.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void PortStateProfile_OfTheDrivers_IsAnEntryOfTheDescriptionOfThePlatform(string key)
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(key);

		// Act
		bool found = platform.TryGetExtension("port-state", out PortStateProfile? profile);

		// Assert
		Assert.True(platform.Extensions.ContainsKey("port-state"));
		Assert.True(found);
		Assert.Equal("display interface {interface}", profile!.StatusCommand);
	}

	/// <summary>
	/// Verifies that the template platforms are what the drivers list for a device type: the driver of VRP lists the platform of its templates for both keys, and the driver of VRPv8 lists its own platform first and the one of VRP after it.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="expected">The platforms in order, comma separated.</param>
	[Theory]
	[InlineData("huawei", "huawei_vrp")]
	[InlineData("huawei_vrp", "huawei_vrp")]
	[InlineData("huawei_vrpv8", "huawei_vrpv8,huawei_vrp")]
	public void TemplatePlatforms_OfTheDrivers_AreThePlatformOfTheTemplatesWithTheFallback(string key, string expected)
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		string[] platforms = [.. registry.Resolve(key).GetTemplatePlatforms(key)];

		// Assert
		Assert.Equal(expected, string.Join(',', platforms));
	}

	/// <summary>
	/// Verifies, as the registry behaves, that the fallback of the driver of VRPv8 to the templates of VRP depends on how the drivers scope was changed: it is listed while the driver of VRPv8 stands alone or
	/// together with the driver of VRP; it is dropped when the driver of VRP is removed on its own after both were added, because the fallback names an alias of the removed driver; and adding the driver of VRP
	/// again does not give it back, because the registry only ever adds to what it dropped.
	/// </summary>
	/// <param name="sequence">The name of the sequence of verbs.</param>
	/// <param name="expected">The template platforms of the key <c>huawei_vrpv8</c> in order, separated by commas.</param>
	[Theory]
	[InlineData("AddVrpv8Only", "huawei_vrpv8,huawei_vrp")]
	[InlineData("AddBoth", "huawei_vrpv8,huawei_vrp")]
	[InlineData("AddBothRemoveVrp", "huawei_vrpv8")]
	[InlineData("AddBothRemoveVrpAddVrpAgain", "huawei_vrpv8")]
	public void TemplatePlatforms_OfTheVrpv8Driver_DependOnTheHistoryOfTheDriversScope(string sequence, string expected)
	{
		// Arrange
		Action<IDriversBuilder> configure = sequence switch
		{
			"AddVrpv8Only" => static drivers => drivers.AddHuaweiVrpv8Driver(),
			"AddBoth" => static drivers => drivers.AddHuaweiDrivers(),
			"AddBothRemoveVrp" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver(),
			"AddBothRemoveVrpAddVrpAgain" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver().AddHuaweiDriver(),
			_ => throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Unknown sequence."),
		};
		DeviceDriverRegistry registry = RegistryOf(configure);

		// Act
		string[] platforms = [.. registry.Resolve(VRPV8).GetTemplatePlatforms(VRPV8)];

		// Assert
		Assert.Equal(expected, string.Join(',', platforms));
	}
}
