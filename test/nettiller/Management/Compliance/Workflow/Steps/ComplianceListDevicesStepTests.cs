// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceListDevicesStepTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>The listing answers for every domain, because the workflow routes each device by the domain it gets here.</summary>
	[Fact]
	public async Task ListDevicesAsync_OfASource_GivesEachNameAndCredentialDomainAndOpensNoSession()
	{
		ListInventorySource source = new(
			ComplianceStepHost.SOURCE,
			ComplianceStepHost.Entry("edge-1"),
			ComplianceStepHost.Entry("edge-2", ComplianceStepHost.BRANCH));
		await using ComplianceStepHost host = new([source]);

		ComplianceListDevicesStepResultV1 result = await host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct);

		Assert.Equal(
			[new ComplianceDeviceV1("edge-1"), new ComplianceDeviceV1("edge-2", ComplianceStepHost.BRANCH)],
			result.Devices.OrderBy(static device => device.Name, StringComparer.Ordinal));
		Assert.Empty(host.DefaultFleet.Sessions);
		Assert.Empty(host.BranchFleet.Sessions);
	}

	/// <summary>A device has to pass every filter, and one value of a filter is enough. Case does not matter.</summary>
	[Fact]
	public async Task ListDevicesAsync_WithFilters_GivesTheDevicesThatPassEveryFilter()
	{
		ListInventorySource source = new(
			ComplianceStepHost.SOURCE,
			ComplianceStepHost.Entry("match", attributes: [("site", "ams"), ("role", "edge"), ("tags", "lab, WAN")]),
			ComplianceStepHost.Entry("other-site", attributes: [("site", "fra"), ("role", "edge"), ("tags", "wan")]),
			ComplianceStepHost.Entry("other-role", attributes: [("site", "ams"), ("role", "core"), ("tags", "wan")]),
			ComplianceStepHost.Entry("other-tag", attributes: [("site", "ams"), ("role", "edge"), ("tags", "lab")]),
			ComplianceStepHost.Entry("no-attributes"));
		await using ComplianceStepHost host = new([source]);

		ComplianceListDevicesStepResultV1 result = await host.Steps().ListDevicesAsync(
			new(ComplianceStepHost.SOURCE) { Sites = ["AMS", "lon"], Roles = ["Edge"], Tags = ["wan", "dmz"] },
			Ct);

		Assert.Equal("match", Assert.Single(result.Devices).Name);
	}

	[Fact]
	public async Task ListDevicesAsync_OfAnUnknownSource_Fails()
	{
		await using ComplianceStepHost host = new([new(ComplianceStepHost.SOURCE, ComplianceStepHost.Entry("edge-1"))]);

		_ = await ComplianceStepHost.FailureOfAsync(() => host.Steps().ListDevicesAsync(new("missing"), Ct));
	}

	/// <summary>A scan that reaches no device must not look like a fleet in which every device is compliant.</summary>
	[Fact]
	public async Task ListDevicesAsync_OfAnEmptySource_Fails()
	{
		await using ComplianceStepHost host = new([new(ComplianceStepHost.SOURCE)]);

		_ = await ComplianceStepHost.FailureOfAsync(() => host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct));
	}

	[Fact]
	public async Task ListDevicesAsync_WithAFilterThatMatchesNoDevice_Fails()
	{
		await using ComplianceStepHost host = new([new(ComplianceStepHost.SOURCE, ComplianceStepHost.Entry("edge-1"))]);

		_ = await ComplianceStepHost.FailureOfAsync(
			() => host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE) { Sites = ["ams"] }, Ct));
	}

	[Fact]
	public async Task ListDevicesAsync_OfAsManyDevicesAsAFleetHolds_GivesAll()
	{
		await using ComplianceStepHost host = new([Fleet(ComplianceWorkflowConstants.MAX_FLEET_DEVICES)]);

		ComplianceListDevicesStepResultV1 result = await host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct);

		Assert.Equal(ComplianceWorkflowConstants.MAX_FLEET_DEVICES, result.Devices.Count);
	}

	/// <summary>The limit is on the devices that are asked for: a filter brings a larger source back within it.</summary>
	[Fact]
	public async Task ListDevicesAsync_OfMoreDevicesThanAFleetHolds_Fails()
	{
		await using ComplianceStepHost host = new([Fleet(ComplianceWorkflowConstants.MAX_FLEET_DEVICES + 1)]);

		_ = await ComplianceStepHost.FailureOfAsync(() => host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct));

		ComplianceListDevicesStepResultV1 filtered = await host.Steps().ListDevicesAsync(
			new(ComplianceStepHost.SOURCE) { Tags = ["first"] },
			Ct);
		_ = Assert.Single(filtered.Devices);
	}

	/// <summary>One listing serves the steps that follow each other closely, and it does not outlive a minute.</summary>
	[Fact]
	public async Task ListDevicesAsync_CalledAgain_ReadsTheSourceAgainOnlyAfterAWhile()
	{
		ListInventorySource source = new(ComplianceStepHost.SOURCE, ComplianceStepHost.Entry("edge-1"));
		await using ComplianceStepHost host = new([source]);

		_ = await host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct);
		_ = await host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct);
		Assert.Equal(1, source.Reads);

		host.Time.Advance(TimeSpan.FromSeconds(61));
		_ = await host.Steps().ListDevicesAsync(new(ComplianceStepHost.SOURCE), Ct);
		Assert.Equal(2, source.Reads);
	}

	private static ListInventorySource Fleet(int count) => new(
		ComplianceStepHost.SOURCE,
		Enumerable.Range(1, count).Select(static number => ComplianceStepHost.Entry(
			string.Create(CultureInfo.InvariantCulture, $"edge-{number}"),
			attributes: number == 1 ? [("tags", "first")] : [])));
}
