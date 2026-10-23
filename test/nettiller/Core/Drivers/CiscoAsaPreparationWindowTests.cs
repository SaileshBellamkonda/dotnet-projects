// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the preparation of a <c>cisco_asa</c> session that need the internals of the core: the validation of the paging step.
/// </summary>
/// <remarks>
/// The tests of the preparation that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaPreparationWindowTests
{
	/// <summary>
	/// Verifies the paging step of the description as data: it validates clean and asks for no window. The ready step and the width step that the driver adds belong to the Cisco package, whose tests pin them.
	/// </summary>
	[Fact]
	public void PagingStep_OfTheDescription_IsValidAndAsksForNoWindow()
	{
		// Arrange
		List<PlatformViolation> violations = [];
		SetupStep paging = Assert.Single(AllDrivers.Registry.Resolve("cisco_asa").Platform.Setup);

		// Act
		paging.Validate(nameof(paging), violations);

		// Assert
		Assert.Empty(violations);
		Assert.Equal(("terminal pager 0", SetupStepRole.Paging), (paging.Command, paging.Role));
		Assert.Equal(TimeSpan.Zero, paging.Settle);
	}
}
