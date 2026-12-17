// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

public sealed partial class PortStateExtensionsTests
{
	/// <summary>
	/// Verifies that the profile a descriptor holds is read as it is, for a platform that no package knows, and that the flags come from the descriptor of the platform.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAPlatformWithItsOwnEntry_AnswersThatEntry()
	{
		// Arrange
		PortStateProfile own = Valid();
		DeviceDriverRegistry registry = RegistryOf(Platform("acme_os", "acme_legacy").WithExtension(own));

		// Act
		ResolvedPortStateProfile? byName = registry.GetPortStateProfile("acme_os");
		ResolvedPortStateProfile? byAlias = registry.GetPortStateProfile("ACME_LEGACY");

		// Assert
		Assert.NotNull(byName);
		Assert.Same(own, byName.Profile);
		Assert.False(byName.CommitAfter);
		Assert.False(byName.SharedCandidate);
		Assert.Equal(byName, byAlias);
	}

	/// <summary>
	/// Verifies that the entry of the description of a replacement driver is read as it is and is not merged with the profile of the vendor package whose platform has the same name: nothing of that profile shows in the answer.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAReplacementDriverWithTheNameOfAVendorPlatformAndItsOwnEntry_AnswersTheOwnEntryOnly()
	{
		// Arrange
		PortStateProfile own = Valid() with { RequiresExplicitAllow = true, SupportsRemediation = true };
		DeviceDriverRegistry registry = RegistryOf(Platform("cisco_nxos").WithExtension(own));
		ResolvedPortStateProfile? vendor = AllDrivers.Registry.GetPortStateProfile("cisco_nxos");
		Assert.NotNull(vendor);
		Assert.False(vendor.Profile.RequiresExplicitAllow);

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile("cisco_nxos");

		// Assert
		Assert.NotNull(resolved);
		Assert.Same(own, resolved.Profile);
		Assert.NotEqual(vendor.Profile, resolved.Profile);
		Assert.True(resolved.Profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies that the exclusion of the entry of a descriptor is applied the way that of the profile of a vendor package is: the device types it lists answer nothing, and the others do.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_OfAnOwnEntryThatExcludesAnAlias_AnswersNullForThatAliasOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(Platform("acme_os", "acme_legacy", "acme_new").WithExtension(Valid() with { ExceptDeviceTypes = ["acme_legacy"] }));

		// Act & Assert
		Assert.Null(registry.GetPortStateProfile("acme_legacy"));
		Assert.Null(registry.GetPortStateProfile("acme_legacy"));
		Assert.NotNull(registry.GetPortStateProfile("acme_new"));
		Assert.NotNull(registry.GetPortStateProfile("acme_os"));
	}

	/// <summary>
	/// Verifies that an update beats the entry of the descriptor, which an add leaves alone: a profile added to a platform whose descriptor holds one is a problem that says to update and changes nothing.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnUpdate_AnswersTheUpdateOverTheOwnEntry()
	{
		// Arrange
		PortStateProfile own = Valid();
		PortStateProfile attached = Valid() with { StatusCommand = "show interface {interface}", DiagnosticCommands = ["show interface {interface}"] };
		(DeviceDriverRegistry added, FeatureCatalog addedCatalog) = Resolve(drivers => AddPlatforms(drivers, Platform("acme_os").WithExtension(own)).AddPortStateProfile("acme_os", attached));
		(DeviceDriverRegistry updated, FeatureCatalog updatedCatalog) = Resolve(drivers => AddPlatforms(drivers, Platform("acme_os").WithExtension(own)).UpdatePortStateProfile("acme_os", attached));

		// Act
		ResolvedPortStateProfile? kept = added.GetPortStateProfile("acme_os");
		ResolvedPortStateProfile? resolved = updated.GetPortStateProfile("acme_os");

		// Assert
		Assert.NotNull(kept);
		Assert.Same(own, kept.Profile);
		Assert.Equal(FeatureSeverity.Problem, Assert.Single(addedCatalog.Findings).Severity);
		Assert.NotNull(resolved);
		Assert.Same(attached, resolved.Profile);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updated.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an update of the profile of a vendor platform beats the profile that the description of the platform carries, for every key of the platform, and that the registry it was applied to is the only one that shows it.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnUpdateOfAVendorPlatform_BeatsTheProfileOfItsDescriptionOnThatRegistryOnly()
	{
		// Arrange
		PortStateProfile attached = Valid();
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.UpdatePortStateProfile("vyatta_vyos", attached));

		// Act
		ResolvedPortStateProfile? byName = registry.GetPortStateProfile("vyos");
		ResolvedPortStateProfile? byAlias = registry.GetPortStateProfile("vyatta_vyos");
		ResolvedPortStateProfile? defaultRegistry = AllDrivers.Registry.GetPortStateProfile("vyos");

		// Assert
		Assert.NotNull(byName);
		Assert.Same(attached, byName.Profile);
		Assert.Same(attached, byAlias!.Profile);
		Assert.NotNull(defaultRegistry);
		Assert.NotSame(attached, defaultRegistry.Profile);
	}

	/// <summary>
	/// Verifies that the last update wins over the profile that was added and over an earlier update, as the registry decides, and that the reader answers what the registry holds.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithSeveralUpdates_AnswersTheLastUpdate()
	{
		// Arrange
		PortStateProfile added = Valid() with { NamePattern = null };
		PortStateProfile firstUpdate = Valid() with { RequiresExplicitAllow = true };
		PortStateProfile lastUpdate = Valid() with { SupportsRemediation = false, ShutdownCommands = [], NoShutdownCommands = [] };
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => AddPlatforms(drivers, Platform("acme_os"))
			.AddPortStateProfile("acme_os", added)
			.UpdatePortStateProfile("acme_os", firstUpdate)
			.UpdatePortStateProfile("acme_os", lastUpdate));

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile("acme_os");

		// Assert
		Assert.NotNull(resolved);
		Assert.Same(lastUpdate, resolved.Profile);
	}

	/// <summary>
	/// Verifies that updating a platform that holds no profile, neither added nor in its description, is a problem and attaches nothing, so the platform keeps answering nothing.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_AfterAnUpdateOfAPlatformThatHoldsNoProfile_ReturnsNullAndReportsAProblem()
	{
		// Arrange
		(DeviceDriverRegistry registry, FeatureCatalog catalog) = Resolve(static drivers => drivers.UpdatePortStateProfile(GENERIC, Valid()));

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile(GENERIC);

		// Assert
		Assert.Null(resolved);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("extension.generic.port-state", finding.Key);
	}

	/// <summary>
	/// Verifies that an entry of another type under the key of the port-state profile answers nothing, even for the name of a platform that carries a profile in a vendor package: the entry is not read as a profile and
	/// nothing else is consulted behind it.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnEntryOfAnotherType_ReturnsNull()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(Platform("vyos", "vyatta_vyos").WithExtension(new ForeignExtension(PortStateProfile.KEY)));

		// Act
		ResolvedPortStateProfile? byName = registry.GetPortStateProfile("vyos");
		ResolvedPortStateProfile? byAlias = registry.GetPortStateProfile("vyatta_vyos");

		// Assert
		Assert.Null(byName);
		Assert.Null(byAlias);
	}

	/// <summary>
	/// Verifies that an attachment of another type under the key of the port-state profile answers nothing either, for a platform that carries no profile on its description, and that the registry is not changed otherwise.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnAttachmentOfAnotherType_ReturnsNull()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => AddPlatforms(drivers, Platform("acme_os")).AddPlatformExtension("acme_os", new ForeignExtension(PortStateProfile.KEY)));

		// Act & Assert
		Assert.Null(registry.GetPortStateProfile("acme_os"));
		Assert.NotNull(registry.GetPortStateProfile("cisco_nxos"));
		Assert.NotNull(registry.GetPortStateProfile("linux"));
		Assert.NotNull(registry.GetPortStateProfile("frr"));
		Assert.NotNull(registry.GetPortStateProfile("vyos"));
		Assert.NotNull(AllDrivers.Registry.GetPortStateProfile("cisco_nxos"));
	}

	/// <summary>
	/// Verifies that the entries of other keys on a platform are not the port-state profile: the profile that the description carries still answers for a platform that holds an extension of another key as well.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAnExtensionUnderAnotherKey_StillAnswersTheProfileOfTheDescription()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddPlatformExtension("cisco_nxos", new ForeignExtension("acme.other")));
		Assert.True(AllDrivers.Registry.TryGetPlatform("cisco_nxos", out PlatformDescriptor? vendor));
		Assert.True(vendor.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? carried));

		// Act
		ResolvedPortStateProfile? resolved = registry.GetPortStateProfile("cisco_nxos");

		// Assert
		Assert.NotNull(resolved);
		Assert.Equal(carried, resolved.Profile);
	}

	/// <summary>
	/// Verifies that a registry customized with a profile for a platform that carries none answers that profile for each key of the platform.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_WithAProfileAttachedToANewPlatform_AnswersItForEveryKey()
	{
		// Arrange
		PortStateProfile attached = Valid();
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => AddPlatforms(drivers, Platform("acme_os", "acme_legacy")).AddPortStateProfile("acme_legacy", attached));

		// Act & Assert
		Assert.Same(attached, registry.GetPortStateProfile("acme_os")!.Profile);
		Assert.Same(attached, registry.GetPortStateProfile("acme_os")!.Profile);
		Assert.Same(attached, registry.GetPortStateProfile("acme_legacy")!.Profile);
	}

	/// <summary>
	/// Verifies that the flags of the answer come from the commit model of the platform the answer is for, whatever the source of the profile: an attachment to a platform with a shared candidate is a shared
	/// candidate, and one to a platform that commits at once is not.
	/// </summary>
	[Fact]
	public void GetPortStateProfile_DerivesTheFlagsFromThePlatformOfTheAttachment()
	{
		// Arrange
		PortStateProfile attached = Valid();
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers
			.UpdatePortStateProfile("juniper_junos", attached)
			.UpdatePortStateProfile("cisco_xr", attached)
			.UpdatePortStateProfile("cisco_ios", attached));

		// Act
		ResolvedPortStateProfile? shared = registry.GetPortStateProfile("juniper");
		ResolvedPortStateProfile? session = registry.GetPortStateProfile("cisco_xr");
		ResolvedPortStateProfile? immediate = registry.GetPortStateProfile("cisco_ios");

		// Assert
		Assert.Equal(new ResolvedPortStateProfile(attached, CommitAfter: true, SharedCandidate: true), shared);
		Assert.Equal(new ResolvedPortStateProfile(attached, CommitAfter: true, SharedCandidate: false), session);
		Assert.Equal(new ResolvedPortStateProfile(attached, CommitAfter: false, SharedCandidate: false), immediate);
	}

	/// <summary>
	/// Verifies the shape of the answer: the profile and the two flags, compared by value.
	/// </summary>
	[Fact]
	public void ResolvedPortStateProfile_IsCompared_ByTheProfileAndTheFlags()
	{
		// Arrange
		PortStateProfile profile = Valid();

		// Act
		ResolvedPortStateProfile first = new(profile, CommitAfter: true, SharedCandidate: false);
		ResolvedPortStateProfile same = new(Valid(), CommitAfter: true, SharedCandidate: false);
		ResolvedPortStateProfile otherFlag = first with { SharedCandidate = true };

		// Assert
		Assert.Same(profile, first.Profile);
		Assert.True(first.CommitAfter);
		Assert.False(first.SharedCandidate);
		Assert.Equal(first, same);
		Assert.NotEqual(first, otherFlag);
	}
}
