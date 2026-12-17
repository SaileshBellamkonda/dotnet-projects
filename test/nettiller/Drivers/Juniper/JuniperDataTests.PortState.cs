// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

public sealed partial class JuniperDataTests
{
	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry under both device types, with the status command, the seven diagnostic commands, the two lines that change the state, the state
	/// patterns, the patterns for an interface that does not exist and the pattern of the name, and the commit flags of a shared candidate, and a host that did not add the driver, or removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddJuniperDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? viaAlias = RegistryOf(static drivers => drivers.AddJuniperDriver()).GetPortStateProfile("juniper");
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddJuniperDriver().RemoveJuniperDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("show interfaces {interface}", added.Profile.StatusCommand);
		Assert.Equal(
			[
				"show interfaces {interface}",
				"show interfaces descriptions {interface}",
				"show interfaces diagnostics optics {interface}",
				"show poe interface {interface}",
				"show lldp neighbors interface {interface}",
				"show interfaces {interface} extensive",
				"show log messages | match {interface} | last 50",
			],
			added.Profile.DiagnosticCommands);
		Assert.Equal(["set interfaces {interface} disable"], added.Profile.ShutdownCommands);
		Assert.Equal(["delete interfaces {interface} disable"], added.Profile.NoShutdownCommands);
		Assert.Equal([@"^Physical interface: \S+, (?:Disabled|Administratively down)\b"], added.Profile.AdminDownPatterns);
		Assert.Equal(["Physical link is Up"], added.Profile.OperUpPatterns);
		Assert.Equal(["Physical link is Down"], added.Profile.OperDownPatterns);
		Assert.Equal(["error: device .* not found", "is not a valid interface name"], added.Profile.NotFoundPatterns);
		Assert.Equal(@"^Physical interface: (?<name>[^,\s]+),", added.Profile.NamePattern);
		Assert.True(added.CommitAfter);
		Assert.True(added.SharedCandidate);
		Assert.NotNull(viaAlias);
		Assert.Equal(added.Profile, viaAlias.Profile);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package
	/// finds one to replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Extensions.ContainsKey("port-state"));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		Assert.Equal("show interfaces {interface}", profile.StatusCommand);
	}

	/// <summary>
	/// Verifies that a host that adds a port-state profile for the platform while the driver is registered gets a start-up problem and no change, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package, it is the one open problem, the options of the container refuse to start with its text, and the profile read from the registry
	/// stays the one of the driver; with the update verb there is no finding and the read profile is the replacement.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile held = ProfileOfTheDriver();
		PortStateProfile replacement = held with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddJuniperDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddJuniperDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.juniper_junos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.juniper_junos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
	}
}
