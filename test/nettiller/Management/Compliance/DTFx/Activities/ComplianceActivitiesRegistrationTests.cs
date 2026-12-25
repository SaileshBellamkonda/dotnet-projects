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
}
