// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceStepsRegistrationTests
{
	[Fact]
	public void AddNetTillerManagementComplianceSteps_WithANullBuilder_Throws()
	{
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(
			static () => ComplianceWorkflowStepsWorkerBuilderExtensions.AddNetTillerManagementComplianceSteps(null!));

		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// The steps are registered once for each credential domain, under its key. The workflows are not: they name the
	/// domain of each step call themselves.
	/// </summary>
	[Fact]
	public void AddNetTillerManagementComplianceSteps_ForTwoDomains_RegistersTheStepsForEachAndTheWorkflowsOnce()
	{
		RecordingWorkerBuilder builder = new();

		_ = builder
			.AddNetTillerManagementComplianceSteps()
			.AddNetTillerManagementComplianceSteps(ComplianceStepHost.BRANCH)
			.AddNetTillerManagementComplianceSteps(ComplianceStepHost.BRANCH);

		Assert.Equal(
			[
				("ManagementCompliance/DeviceScan", "V1"),
				("ManagementCompliance/FleetScan", "V1"),
				("ManagementCompliance/FleetScheduledScan", "V1"),
			],
			builder.Workflows.Order());
		Assert.Equal(
			[
				("ManagementCompliance/ListDevices", "V1"),
				("ManagementCompliance/ReadBaseline", "V1"),
				("ManagementCompliance/Scan", "V1"),
				("branch/ManagementCompliance/ListDevices", "V1"),
				("branch/ManagementCompliance/ReadBaseline", "V1"),
				("branch/ManagementCompliance/Scan", "V1"),
			],
			builder.Steps.OrderBy(static step => step.Name, StringComparer.Ordinal));
	}

	/// <summary>A scan keeps every configuration it reads, so a host without an archive store does not start.</summary>
	[Fact]
	public async Task AddNetTillerManagementComplianceSteps_WithoutAnArchiveStore_IsRefusedAtStart()
	{
		await using ComplianceStepHost host = new([new(ComplianceStepHost.SOURCE)], archive: false);

		AggregateException refused = Assert.Throws<AggregateException>(() => host.Services.GetRequiredService<IStartupValidator>().Validate());

		// One refusal for each of the two domains of the host.
		Assert.Equal(2, refused.InnerExceptions.Count);
		Assert.All(refused.InnerExceptions, static inner => Assert.IsType<OptionsValidationException>(inner));
	}
}
