// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Conformance of the device types that have no templates of their own and use those of another platform: the recorded device outputs of the IOS templates (in the pack of the Cisco package) and the VRP templates (in the pack of the Huawei package, which the host adds with the default templates), replayed through the structured chain of a host
/// for the platform of the device type (<c>cisco_ioswlc</c>, the IOS-based wireless controller, and <c>huawei_vrpv8</c>), must reproduce the expected records of the fixture. The control row is <c>cisco_xe</c>, which has always
/// used the IOS templates. The fixtures are the curated copies of the folders of the platforms the templates belong to. The confidence is the one of the recorded outputs: no device of these types was available.
/// </summary>
/// <param name="host">The host whose chain is asked, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FallbackFixtureConformanceTests(ChainHost host) : IClassFixture<ChainHost>
{
	private static readonly (string DevicePlatform, string FixtureId)[] _cases =
	[
		("cisco_ioswlc", "cisco_ios/show_ap_summary/cisco_ios_show_ap_summary"),
		("cisco_ioswlc", "cisco_ios/show_ap_summary/cisco_ios_show_ap_summary2"),
		("cisco_ioswlc", "cisco_ios/show_ap_cdp_neighbors/cisco_ios_show_ap_cdp_neighbors"),
		("cisco_ioswlc", "cisco_ios/show_wireless_tag_policy_summary/show_wireless_tag_policy_summary"),
		("cisco_ioswlc", "cisco_ios/show_version/cisco_ios_show_version4"),
		("cisco_ioswlc", "cisco_ios/show_version/cisco_ios_show_version5"),
		("cisco_xe", "cisco_ios/show_version/cisco_ios_show_version4"),
		("cisco_xe", "cisco_ios/show_version/cisco_ios_show_version5"),
		("huawei_vrpv8", "huawei_vrp/display_version/huawei_vrp_display_version"),
		("huawei_vrpv8", "huawei_vrp/display_version/huawei_vrp_display_version1"),
		("huawei_vrpv8", "huawei_vrp/display_version/huawei_vrp_display_version2"),
		("huawei_vrpv8", "huawei_vrp/display_device/huawei_vrp_display_device"),
		("huawei_vrpv8", "huawei_vrp/display_device/huawei_vrp_display_device_all"),
		("huawei_vrpv8", "huawei_vrp/display_vlan/huawei_vrp_display_vlan_2"),
	];

	/// <summary>Gets the device platform and the fixture of every case.</summary>
	/// <returns>One case per device platform and fixture.</returns>
	public static TheoryData<string, string> Cases()
	{
		TheoryData<string, string> cases = [];
		foreach ((string devicePlatform, string fixtureId) in _cases)
		{
			cases.Add(devicePlatform, fixtureId);
		}

		return cases;
	}

	/// <summary>The device output of a fixture, parsed for the platform of a device type that falls back to the templates of another platform, gives exactly the expected records.</summary>
	/// <param name="devicePlatform">The template platform of the device type.</param>
	/// <param name="fixtureId">The identifier of the curated fixture, <c>platform/command_directory/name</c>.</param>
	[Theory]
	[MemberData(nameof(Cases))]
	public void TryParse_FixtureOfTheFallbackPlatform_ReproducesTheExpectedRecordsForTheDeviceType(string devicePlatform, string fixtureId)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(devicePlatform);
		ArgumentNullException.ThrowIfNull(fixtureId);
		ConformanceFixture fixture = ConformanceFixture.FromId(ConformanceLocations.CuratedFixturesDirectory, fixtureId);
		ChainCliOutputParser parser = new(host.Chain, devicePlatform);

		// Act
		string? failure = FixtureRunner.Run(parser, fixture);

		// Assert
		if (failure is not null)
		{
			Assert.Fail(devicePlatform + ": " + failure);
		}
	}

	/// <summary>The cases name curated fixtures only, so that the sync of the fixtures keeps them and the run needs no checkout of the collection.</summary>
	[Fact]
	public void Cases_NameOnlyFixturesOfTheCuratedTree()
	{
		// Arrange
		HashSet<string> curated = [.. FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory).Select(static fixture => fixture.Id)];

		// Act
		string[] missing = [.. _cases.Select(static row => row.FixtureId).Where(id => !curated.Contains(id))];

		// Assert
		Assert.Empty(missing);
	}
}
