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
