// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceActivitiesRegistrationTests
{
	[Fact]
	public void AddNetTillerManagementComplianceActivities_WithANullBuilder_Throws()
	{
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(
			static () => ComplianceDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerManagementComplianceActivities(null!));

		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>The activities are registered once for each credential domain, under its key.</summary>
	[Fact]
	public void AddNetTillerManagementComplianceActivities_ForTwoDomains_RegistersTheActivitiesForEach()
	{
		ServiceCollection services = new();

		_ = services.AddDurableTaskWorker(static worker => worker
			.AddNetTillerManagementComplianceActivities()
			.AddNetTillerManagementComplianceActivities(ComplianceActivityHost.BRANCH)
			.AddNetTillerManagementComplianceActivities(ComplianceActivityHost.BRANCH));

		Assert.Equal(
			[
				("ManagementCompliance/ListDevices", "V1"),
				("ManagementCompliance/ReadBaseline", "V1"),
				("ManagementCompliance/Scan", "V1"),
				("branch/ManagementCompliance/ListDevices", "V1"),
				("branch/ManagementCompliance/ReadBaseline", "V1"),
				("branch/ManagementCompliance/Scan", "V1"),
			],
			services
				.Where(static descriptor => descriptor.ServiceType == typeof(ObjectCreator<TaskActivity>))
				.Select(static descriptor => (ObjectCreator<TaskActivity>)descriptor.ImplementationInstance!)
				.Select(static creator => (creator.Name, creator.Version))
				.OrderBy(static creator => creator.Name, StringComparer.Ordinal));
	}

	/// <summary>A scan keeps every configuration it reads, so a host without an archive store does not start.</summary>
	[Fact]
	public async Task AddNetTillerManagementComplianceActivities_WithoutAnArchiveStore_IsRefusedAtStart()
	{
		await using ComplianceActivityHost host = new([new(ComplianceActivityHost.SOURCE)], archive: false);

		AggregateException refused = Assert.Throws<AggregateException>(() => host.Services.GetRequiredService<IStartupValidator>().Validate());

		// One refusal for each of the two domains of the host.
		Assert.Equal(2, refused.InnerExceptions.Count);
		Assert.All(refused.InnerExceptions, static inner => Assert.IsType<OptionsValidationException>(inner));
	}
}
