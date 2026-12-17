// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.DenyLists;

public sealed partial class DenyListsListVerbTests
{
	#region Removing and updating a list

	/// <summary>
	/// Verifies that removing the list of one device type removes that list, records the removal for this package as the actor and leaves the driver, the other lists and the validation of the options as they were.
	/// </summary>
	[Fact]
	public void RemoveDangerousCommandLists_OfAListThatIsThere_RemovesItAndLeavesTheDriver()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists().RemoveDangerousCommandLists("cisco_ios"));

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(registry.IsSupported("cisco_ios"));
		Assert.Null(ListOf(registry, "cisco_ios"));
		Assert.Null(ListOf(registry, "cisco_xe"));
		Assert.Equal(_listed.Where(static name => name != "cisco_ios"), PlatformsWithAList(registry));
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, ListKey("cisco_ios"), FeatureAction.Removed, FeatureScope.Container, null, PACKAGE), catalog.History);
		Assert.Empty(catalog.Findings);
		Assert.Null(Record.Exception(() => OptionsOf(services)));
	}

	/// <summary>
	/// Verifies that removing the list of a device type that has none is information that there was nothing to remove, never a problem, and records nothing, whether the platform is there or not.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("generic")]
	[InlineData("acme_os")]
	public void RemoveDangerousCommandLists_OfAnAbsentList_IsInformationAndRecordsNothing(string deviceType)
	{
		// Arrange
		ServiceCollection services = Services(drivers => drivers.RemoveDangerousCommandLists(deviceType));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Equal(ListKey(deviceType), finding.Key);
		Assert.Contains("nothing to remove", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.DoesNotContain(catalog.History, static record => record.Key.EndsWith(KEY, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the removal of a list that was added for a device type that has no driver removes it, records the removal, and leaves a driver that is added afterwards with no list.
	/// </summary>
	[Fact]
	public void RemoveDangerousCommandLists_OfAListHeldForAnAbsentDriver_RemovesItBeforeTheDriverComes()
	{
		// Arrange
		ServiceCollection services = Services(static drivers =>
		{
			_ = drivers.AddDangerousCommandLists("acme_os", _custom).RemoveDangerousCommandLists("acme_os");
			Acme(drivers);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Null(ListOf(registry, "acme_os"));
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], catalog.History.Where(static record => record.Key == ListKey("acme_os")).Select(static record => record.Action));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies how the removal reads the device type: the letter case and the white space around it do not matter, an alias stands for its platform, and a name with a protocol suffix is no key, so it removes nothing and is information, and the list of the platform stays.
	/// </summary>
	/// <param name="deviceType">The device type as the call spells it.</param>
	/// <param name="removed">Whether the list of <c>cisco_ios</c> is gone afterwards.</param>
	[Theory]
	[InlineData("cisco_ios", true)]
	[InlineData(" Cisco_IOS\t", true)]
	[InlineData("cisco_xe", true)]
	[InlineData("cisco_ioswlc", true)]
	[InlineData("cisco_ios_ssh", false)]
	[InlineData("cisco_ios_telnet", false)]
	public void RemoveDangerousCommandLists_ReadsTheDeviceTypeAsTheDriversScopeReadsAPlatform(string deviceType, bool removed)
	{
		// Arrange
		ServiceCollection services = Services(drivers => drivers.AddDangerousCommandLists().RemoveDangerousCommandLists(deviceType));

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(removed, ListOf(registry, "cisco_ios") is null);
		Assert.Equal(removed ? 0 : 1, catalog.Findings.Count);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal also takes a list that the description of the platform holds or another package attached, and records this package as the actor.
	/// </summary>
	[Fact]
	public void RemoveDangerousCommandLists_OfAListAnotherPackageAttached_RemovesItAndNamesThisPackageAsTheActor()
	{
		// Arrange
		ServiceCollection services = Services(static drivers =>
		{
			_ = drivers.AddPlatformExtension("cisco_ios", _custom);
			_ = drivers.RemoveDangerousCommandLists("cisco_ios");
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Null(ListOf(registry, "cisco_ios"));
		Assert.Equal([(FeatureAction.Added, CORE), (FeatureAction.Removed, PACKAGE)], catalog.History.Where(static record => record.Key == ListKey("cisco_ios")).Select(static record => (record.Action, record.Owner)));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that updating the list of a device type replaces the list that is held, the library list included, keeps the owner and settles no finding, and that the registry answers the new list.
	/// </summary>
	[Fact]
	public void UpdateDangerousCommandLists_OfAListThatIsThere_ReplacesIt()
	{
		// Arrange
		DangerousCommandList replacement = new() { Commands = ["reload", "show tech-support"] };
		ServiceCollection services = Services(drivers => drivers.AddDangerousCommandLists().UpdateDangerousCommandLists("cisco_ios", replacement));

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(replacement, ListOf(registry, "cisco_ios"));
		Assert.Equal(replacement, ListOf(registry, "cisco_xe"));
		Assert.Equal(["reload", "write erase", "format"], ListOf(registry, "cisco_nxos")!.Commands);
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, ListKey("cisco_ios"), FeatureAction.Updated, FeatureScope.Container, null, PACKAGE), catalog.History);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that updating the list of a device type that has none is a problem of the feature log for this package, never information, and attaches nothing, whether the platform is there or not.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("acme_os")]
	public void UpdateDangerousCommandLists_OfAnAbsentList_IsAProblemAndAttachesNothing(string deviceType)
	{
		// Arrange
		ServiceCollection services = Services(drivers => drivers.UpdateDangerousCommandLists(deviceType, _custom));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding problem = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(ListKey(deviceType), problem.Key);
		Assert.Empty(PlatformsWithAList(RegistryOf(services)));
		Assert.DoesNotContain(catalog.History, static record => record.Key.EndsWith(KEY, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that updating a list that was added for a device type that has no driver replaces the list that is held, and that the driver that comes later gets the new one.
	/// </summary>
	[Fact]
	public void UpdateDangerousCommandLists_OfAListHeldForAnAbsentDriver_ReplacesItAndTheDriverGetsTheNewOne()
	{
		// Arrange
		DangerousCommandList replacement = new() { Commands = ["acme erase"] };
		ServiceCollection services = Services(drivers =>
		{
			_ = drivers.AddDangerousCommandLists("acme_os", _custom).UpdateDangerousCommandLists("acme_os", replacement);
			Acme(drivers);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(replacement, ListOf(registry, "acme_os"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(CatalogOf(services).OpenProblems);
	}

	/// <summary>
	/// Verifies that adding a different list for a device type that holds one is a problem of the feature log for this package, that the list that was held stays, and that an equal list is no problem.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_WithADifferentListForAHeldDeviceType_IsAProblemAndTheHeldListStays()
	{
		// Arrange
		DangerousCommandList held = new() { Commands = ["acme wipe"] };
		ServiceCollection services = Services(static drivers =>
		{
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme wipe"] }).AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme wipe"] });
			_ = drivers.AddDangerousCommandLists("acme_os", new DangerousCommandList { Commands = ["acme halt"] });
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(held, ListOf(registry, "acme_os"));
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(ListKey("acme_os"), problem.Key);
		Assert.Single(catalog.History, static record => record.Key == ListKey("acme_os"));
	}

	/// <summary>
	/// Verifies that adding the lists of the library again after the list of one device type was replaced is one problem of the feature log, for that device type only, the data-item rule of the drivers scope, and that the list that replaced the library list
	/// stays: the lists of the other device types are not touched.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_AgainAfterAnUpdate_IsAProblemForTheUpdatedDeviceTypeOnly()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists().UpdateDangerousCommandLists("cisco_ios", _custom).AddDangerousCommandLists());

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(_custom, ListOf(registry, "cisco_ios"));
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(ListKey("cisco_ios"), problem.Key);
		Assert.Equal(_listed, PlatformsWithAList(registry));
		Assert.Equal(["reboot", "poweroff", "delete system image"], ListOf(registry, "vyos")!.Commands);
	}

	#endregion
}
