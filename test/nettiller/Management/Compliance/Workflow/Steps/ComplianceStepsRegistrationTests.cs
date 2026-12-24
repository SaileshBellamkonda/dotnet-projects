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
}
