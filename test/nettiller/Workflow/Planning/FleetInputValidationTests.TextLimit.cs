// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

public sealed partial class FleetInputValidationTests
{
	#region ValidateTextLimit

	/// <summary>
	/// Verifies that a fleet backup that asks for the configuration text is accepted up to the text limit, and that the limit is far below the cap of a run without text.
	/// </summary>
	[Fact]
	public void ValidateTextLimit_WithinTheLimit_IsValid()
	{
		// Arrange
		DeviceTargetV2[] targets = [.. Enumerable.Range(1, NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS).Select(static index => Target("r" + index.ToString(CultureInfo.InvariantCulture)))];

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateTextLimit(includeText: true, targets));
		Assert.True(NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS < NetTillerWorkflowConstants.MAX_FLEET_TARGETS);
	}

	/// <summary>
	/// Verifies that more targets than the text limit are refused when the text is asked for, with a message that names the limit and the count, and are accepted when it is not.
	/// </summary>
	[Fact]
	public void ValidateTextLimit_AboveTheLimit_IsRefusedOnlyWhenTheTextIsAskedFor()
	{
		// Arrange
		DeviceTargetV2[] targets = [.. Enumerable.Range(1, NetTillerWorkflowConstants.MAX_FLEET_TEXT_TARGETS + 1).Select(static index => Target("r" + index.ToString(CultureInfo.InvariantCulture)))];

		// Act & Assert
		Assert.Equal("A fleet backup that includes the configuration text accepts at most 25 targets but 26 were supplied.", FleetInputValidation.ValidateTextLimit(includeText: true, targets));
		Assert.Null(FleetInputValidation.ValidateTextLimit(includeText: false, targets));
	}

	/// <summary>
	/// Verifies that a missing target list is left to the target rules: the text limit has nothing to count.
	/// </summary>
	[Fact]
	public void ValidateTextLimit_WithoutTargets_ReportsNothing()
	{
		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateTextLimit(includeText: true, null));
	}

	#endregion
}
