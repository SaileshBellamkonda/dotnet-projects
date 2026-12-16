// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosVerbTests
{
	/// <summary>
	/// Verifies that the remove verb takes the driver out of the registry under all three keys and leaves the registry as a host without it has it: the keys are gone, the other keys and the effective items of the drivers are those of the host that never added it, and the removal
	/// writes no finding.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_AfterTheAdd_RemovesTheThreeKeysAndLeavesTheRegistryAsWithoutTheDriver()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.All(_threeKeys, key => Assert.False(removed.Keys[key].HasPlatform));
		Assert.Equal(plain.Effective.Where(static record => record.Seam == FeatureSeams.DRIVER), removed.Effective.Where(static record => record.Seam == FeatureSeams.DRIVER));
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies, as observed, that the remove verb leaves the two switches of the aliases in force: the configuration-rules scope has no verb that takes a switch out, so the two switches are still effective items after the removal and no Removed entry touched them. The aliases
	/// get the same family that a device type that no platform names gets, so nothing a host can see changes.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_AfterTheAdd_LeavesTheTwoAliasSwitchesInForce()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Assert
		Assert.Equal(2, removed.Effective.Count(IsAliasSwitch));
		Assert.Equal(2, removed.History.Count(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added));
		Assert.DoesNotContain(removed.History, static record => IsAliasSwitch(record) && record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies, as observed, that the driver comes back when the add verb is called after the remove verb: the registry of the host is the one of a host that added the driver once, the log holds the two adds and the removal of the driver, and the two switches are recorded
	/// once, because they were never taken out.
	/// </summary>
	[Fact]
	public void AddVyosDriver_AfterTheRemoveVerb_PutsTheDriverBackAndRecordsTheSwitchesOnce()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddVyosDriver());

		// Act
		HostView again = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver().AddVyosDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, again.DeviceTypes);
		Assert.Equal(once.Keys, again.Keys);
		Assert.Equal(once.PortStateProfiles, again.PortStateProfiles);
		Assert.Equal(once.DetectionHolders, again.DetectionHolders);
		Assert.Equal(2, again.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Equal(1, again.History.Count(static record => record.Seam == FeatureSeams.DRIVER && record.Key == KEY && record.Action == FeatureAction.Removed));
		Assert.Equal(2, again.History.Count(static record => IsAliasSwitch(record) && record.Action == FeatureAction.Added));
		Assert.Equal(2, again.Effective.Count(IsAliasSwitch));
		Assert.Empty(again.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: one finding for the driver, which names the key and the owner of this package, and no key and no effective item changes.
	/// </summary>
	[Fact]
	public void RemoveVyosDriver_WithoutTheDriver_IsInformationAboutTheDriverAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveVyosDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Equal(plain.History.Count, removed.History.Count);
		FeatureFinding finding = Assert.Single(removed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
	}

	/// <summary>
	/// Verifies that the detection signatures and the port-state profile go with the driver, for all three keys: no platform of a host without the driver carries the greeting fingerprint of VyOS or a profile, the three keys of the host that added the driver are the only ones that
	/// do (the aliases resolve to the same platform), and the host that removed the driver holds neither again.
	/// </summary>
	[Fact]
	public void TheDriver_ThenRemove_PutsTheFingerprintsAndTheProfileInThePlatformAndTakesThemOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView host = Build(static drivers => drivers.AddVyosDriver());
		HostView removed = Build(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.False(plain.HasPortStateProfile(key)));
		Assert.Equal(_threeKeys, host.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.True(host.HasPortStateProfile(key)));
		Assert.Empty(removed.DetectionHolders);
		Assert.All(_threeKeys, key => Assert.False(removed.HasPortStateProfile(key)));
	}
}
