// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

public sealed partial class UmbrellaVerbsTests
{
	/// <summary>
	/// Verifies that the verb that adds the Linux drivers adds the key of the Linux platform, the key of the FRRouting platform and the key of the VyOS platform with its two aliases to the registry of a host, with the driver of the Linux package behind the first, the driver of the Frr package behind the second and the driver of the Vyos package behind the three others, and leaves the driver behind every other key as it was.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnAHost_AddsTheLinuxFrrAndVyosKeysAndChangesNoOtherDriver()
	{
		// Arrange
		HostView plain = BuildHost(static _ => { });

		// Act
		HostView withVerb = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Assert
		Assert.Equal([.. plain.DeviceTypes.Concat([LINUX_KEY, FRR_KEY, VYOS_KEY, VYATTA_VYOS_ALIAS, BROCADE_VYOS_ALIAS]).Order(StringComparer.Ordinal)], withVerb.DeviceTypes);
		foreach (string key in plain.DeviceTypes)
		{
			Assert.Equal(plain.DriverTypes[plain.DeviceTypes.ToList().IndexOf(key)], withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(key)]);
		}

		Type linux = withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(LINUX_KEY)];
		Assert.Equal("LinuxDriver", linux.Name);
		Assert.Equal(LINUX_OWNER, linux.Assembly.GetName().Name);
		Type frr = withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(FRR_KEY)];
		Assert.Equal("FrrDriver", frr.Name);
		Assert.Equal(FRR_OWNER, frr.Assembly.GetName().Name);
		Type vyos = withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(VYOS_KEY)];
		Assert.Equal("VyosDriver", vyos.Name);
		Assert.Equal(VYOS_OWNER, vyos.Assembly.GetName().Name);
		Assert.Equal(vyos, withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(VYATTA_VYOS_ALIAS)]);
		Assert.Equal(vyos, withVerb.DriverTypes[withVerb.DeviceTypes.ToList().IndexOf(BROCADE_VYOS_ALIAS)]);
	}

	/// <summary>
	/// Verifies what the verb that adds the Linux drivers writes to the feature log of a host: the records of the host without it, then the record of the Linux driver under the owner of its package, the record of the command set of the file transfer to a Linux host under the core, the record of the Frr driver under the owner of its package, the record of the Vyos driver under the owner of its package and the records of the two switches of its aliases under the core, and no finding.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnAHost_WritesTheDriverRecordAndTheCommandSetRecordAfterTheOthers()
	{
		// Arrange
		HostView plain = BuildHost(static _ => { });

		// Act
		HostView withVerb = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Assert
		Assert.Equal(plain.History, withVerb.History.Take(plain.History.Count));
		FeatureRecord[] added = [.. withVerb.History.Skip(plain.History.Count)];
		Assert.Equal(6, added.Length);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, LINUX_KEY, FeatureAction.Added, FeatureScope.Container, null, LINUX_OWNER), added[0]);
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, LINUX_COMMAND_SET_KEY, FeatureAction.Added, FeatureScope.Container, null, CORE_OWNER), added[1]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, FRR_KEY, FeatureAction.Added, FeatureScope.Container, null, FRR_OWNER), added[2]);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, VYOS_KEY, FeatureAction.Added, FeatureScope.Container, null, VYOS_OWNER), added[3]);
		Assert.All(added.Skip(4), static record => Assert.Equal(FeatureSeams.CONFIG_RULE, record.Seam));
		Assert.All(added.Skip(4), static record => Assert.Equal(FeatureAction.Added, record.Action));
		Assert.All(added.Skip(4), static record => Assert.Equal(CORE_OWNER, record.Owner));
		Assert.Equal(plain.Findings, withVerb.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers, called twice on a host, leaves the registry and the feature log as one call leaves them, and writes no finding: a second call is the same driver again.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_CalledTwiceOnAHost_ChangesNothingTheSecondTime()
	{
		// Arrange
		HostView once = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Act
		HostView twice = BuildHost(static drivers => drivers.AddLinuxDrivers().AddLinuxDrivers());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.DriverTypes, twice.DriverTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Equal(once.Findings, twice.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers followed by the verb that adds the default drivers records the Linux driver, the Frr driver and the Vyos driver once each (and the two switches of the Vyos aliases once each), so the default drivers hold the same drivers as the verb of the Linux drivers adds.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_FollowedByTheDefaultDrivers_RecordsTheLinuxFrrAndVyosDriversOnce()
	{
		// Arrange
		HostView defaults = BuildHost(static drivers => drivers.AddDefaultDrivers());

		// Act
		HostView both = BuildHost(static drivers => drivers.AddLinuxDrivers().AddDefaultDrivers());

		// Assert
		Assert.Equal(defaults.DeviceTypes, both.DeviceTypes);
		Assert.Equal(defaults.DriverTypes, both.DriverTypes);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == LINUX_KEY && record.Action == FeatureAction.Added);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == LINUX_COMMAND_SET_KEY && record.Action == FeatureAction.Added);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == FRR_KEY && record.Action == FeatureAction.Added);
		Assert.Single(both.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VYOS_KEY && record.Action == FeatureAction.Added);
		Assert.Equal(defaults.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), both.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
		Assert.Equal(defaults.Findings, both.Findings);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers takes no vendor driver other than the Linux driver, the Frr driver and the Vyos driver along: the other vendor keys of the umbrella are not in the registry of the host that called it.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnAHost_AddsNoOtherVendorDriver()
	{
		// Act
		HostView withVerb = BuildHost(static drivers => drivers.AddLinuxDrivers());

		// Assert
		Assert.Contains(LINUX_KEY, withVerb.DeviceTypes);
		Assert.Contains(FRR_KEY, withVerb.DeviceTypes);
		Assert.Contains(VYOS_KEY, withVerb.DeviceTypes);
		Assert.Contains(VYATTA_VYOS_ALIAS, withVerb.DeviceTypes);
		Assert.Contains(BROCADE_VYOS_ALIAS, withVerb.DeviceTypes);
		Assert.DoesNotContain(MIKROTIK_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(NOKIA_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(PALOALTO_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(JUNIPER_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(FORTINET_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_KEY, withVerb.DeviceTypes);
		Assert.DoesNotContain(HUAWEI_VRPV8_KEY, withVerb.DeviceTypes);
		Assert.All(_ciscoKeys, key => Assert.DoesNotContain(key, withVerb.DeviceTypes));
	}

	/// <summary>
	/// Verifies that the verb that adds the default drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void AddDefaultDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.AddDefaultDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that removes the default drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void RemoveDefaultDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.RemoveDefaultDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that adds the Linux drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void AddLinuxDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.AddLinuxDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}

	/// <summary>
	/// Verifies that the verb that removes the Linux drivers removes the Linux driver, the Frr driver and the Vyos driver under the owners of their packages and nothing else, in the order in which they are added, and returns the builder it was called on.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnABuilder_RemovesTheLinuxFrrAndVyosDriversAndReturnsTheSameBuilder()
	{
		// Arrange
		RecordingDriversBuilder builder = new();

		// Act
		IDriversBuilder returned = builder.RemoveLinuxDrivers();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal([(LINUX_OWNER, LINUX_KEY), (FRR_OWNER, FRR_KEY), (VYOS_OWNER, VYOS_KEY)], builder.Removed);
		Assert.Empty(builder.Added);
	}

	/// <summary>
	/// Verifies that adding and then removing the Linux drivers leaves the keys and the drivers of a host that never held them.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnAHostThatAddedThem_LeavesTheKeysAndTheDriversOfAHostWithoutThem()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView removed = BuildHost(static drivers => drivers.AddLinuxDrivers().RemoveLinuxDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.DriverTypes, removed.DriverTypes);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == LINUX_KEY && record.Action == FeatureAction.Removed && record.Owner == LINUX_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.PLATFORM_DATA && record.Key == LINUX_COMMAND_SET_KEY && record.Action == FeatureAction.Removed && record.Owner == LINUX_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == FRR_KEY && record.Action == FeatureAction.Removed && record.Owner == FRR_OWNER);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == VYOS_KEY && record.Action == FeatureAction.Removed && record.Owner == VYOS_OWNER);
	}

	/// <summary>
	/// Verifies that removing the Linux drivers from a host that does not hold them changes no key and records information only.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnAHostWithoutThem_ChangesNoKeyAndRecordsInformation()
	{
		// Arrange
		HostView plain = BuildHost(null);

		// Act
		HostView removed = BuildHost(static drivers => drivers.RemoveLinuxDrivers());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.DriverTypes, removed.DriverTypes);
		FeatureFinding[] added = [.. removed.Findings.Except(plain.Findings)];
		Assert.All(added, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Equal([FRR_KEY, LINUX_KEY, VYOS_KEY], [.. added.Where(static finding => finding.Seam == FeatureSeams.DRIVER).Select(static finding => finding.Key).Order(StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies that the verb that removes the Linux drivers checks its argument first and names it.
	/// </summary>
	[Fact]
	public void RemoveLinuxDrivers_OnANullBuilder_ThrowsAndNamesTheBuilder()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(static () => UmbrellaDriverExtensions.RemoveLinuxDrivers(null!));

		// Assert
		Assert.Equal("drivers", error.ParamName);
	}
}
