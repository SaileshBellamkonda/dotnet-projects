// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceListDevicesActivityTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>The listing answers for every domain, because the orchestration routes each device by the domain it gets here.</summary>
	[Fact]
	public async Task ListDevicesAsync_OfASource_GivesEachNameAndCredentialDomainAndOpensNoSession()
	{
		ListInventorySource source = new(
			ComplianceActivityHost.SOURCE,
			ComplianceActivityHost.Entry("edge-1"),
			ComplianceActivityHost.Entry("edge-2", ComplianceActivityHost.BRANCH));
		await using ComplianceActivityHost host = new([source]);

		ComplianceListDevicesActivityResultV1 result = await host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE));

		Assert.Equal(
			[new ComplianceDeviceV1("edge-1"), new ComplianceDeviceV1("edge-2", ComplianceActivityHost.BRANCH)],
			result.Devices.OrderBy(static device => device.Name, StringComparer.Ordinal));
		Assert.Empty(host.DefaultFleet.Sessions);
		Assert.Empty(host.BranchFleet.Sessions);
	}

	/// <summary>A device has to pass every filter, and one value of a filter is enough. Case does not matter.</summary>
	[Fact]
	public async Task ListDevicesAsync_WithFilters_GivesTheDevicesThatPassEveryFilter()
	{
		ListInventorySource source = new(
			ComplianceActivityHost.SOURCE,
			ComplianceActivityHost.Entry("match", attributes: [("site", "ams"), ("role", "edge"), ("tags", "lab, WAN")]),
			ComplianceActivityHost.Entry("other-site", attributes: [("site", "fra"), ("role", "edge"), ("tags", "wan")]),
			ComplianceActivityHost.Entry("other-role", attributes: [("site", "ams"), ("role", "core"), ("tags", "wan")]),
			ComplianceActivityHost.Entry("other-tag", attributes: [("site", "ams"), ("role", "edge"), ("tags", "lab")]),
			ComplianceActivityHost.Entry("no-attributes"));
		await using ComplianceActivityHost host = new([source]);

		ComplianceListDevicesActivityResultV1 result = await host.Activities().ListDevicesAsync(
			new(ComplianceActivityHost.SOURCE) { Sites = ["AMS", "lon"], Roles = ["Edge"], Tags = ["wan", "dmz"] });

		Assert.Equal("match", Assert.Single(result.Devices).Name);
	}

	[Fact]
	public async Task ListDevicesAsync_OfAnUnknownSource_Fails()
	{
		await using ComplianceActivityHost host = new([new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry("edge-1"))]);

		_ = await ComplianceActivityHost.FailureOfAsync(() => host.Activities().ListDevicesAsync(new("missing")));
	}

	/// <summary>A scan that reaches no device must not look like a fleet in which every device is compliant.</summary>
	[Fact]
	public async Task ListDevicesAsync_OfAnEmptySource_Fails()
	{
		await using ComplianceActivityHost host = new([new(ComplianceActivityHost.SOURCE)]);

		_ = await ComplianceActivityHost.FailureOfAsync(() => host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE)));
	}

	[Fact]
	public async Task ListDevicesAsync_WithAFilterThatMatchesNoDevice_Fails()
	{
		await using ComplianceActivityHost host = new([new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry("edge-1"))]);

		_ = await ComplianceActivityHost.FailureOfAsync(
			() => host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE) { Sites = ["ams"] }));
	}

	[Fact]
	public async Task ListDevicesAsync_OfAsManyDevicesAsAFleetHolds_GivesAll()
	{
		await using ComplianceActivityHost host = new([Fleet(ComplianceActivityConstants.MAX_FLEET_DEVICES)]);

		ComplianceListDevicesActivityResultV1 result = await host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE));

		Assert.Equal(ComplianceActivityConstants.MAX_FLEET_DEVICES, result.Devices.Count);
	}

	/// <summary>The limit is on the devices that are asked for: a filter brings a larger source back within it.</summary>
	[Fact]
	public async Task ListDevicesAsync_OfMoreDevicesThanAFleetHolds_Fails()
	{
		await using ComplianceActivityHost host = new([Fleet(ComplianceActivityConstants.MAX_FLEET_DEVICES + 1)]);

		_ = await ComplianceActivityHost.FailureOfAsync(() => host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE)));

		ComplianceListDevicesActivityResultV1 filtered = await host.Activities().ListDevicesAsync(
			new(ComplianceActivityHost.SOURCE) { Tags = ["first"] });
		_ = Assert.Single(filtered.Devices);
	}

	/// <summary>One listing serves the activities that follow each other closely, and it does not outlive a minute.</summary>
	[Fact]
	public async Task ListDevicesAsync_CalledAgain_ReadsTheSourceAgainOnlyAfterAWhile()
	{
		ListInventorySource source = new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry("edge-1"));
		await using ComplianceActivityHost host = new([source]);

		_ = await host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE));
		_ = await host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE));
		Assert.Equal(1, source.Reads);

		host.Time.Advance(TimeSpan.FromSeconds(61));
		_ = await host.Activities().ListDevicesAsync(new(ComplianceActivityHost.SOURCE));
		Assert.Equal(2, source.Reads);
	}

	private static ListInventorySource Fleet(int count) => new(
		ComplianceActivityHost.SOURCE,
		Enumerable.Range(1, count).Select(static number => ComplianceActivityHost.Entry(
			string.Create(CultureInfo.InvariantCulture, $"edge-{number}"),
			attributes: number == 1 ? [("tags", "first")] : [])));
}
