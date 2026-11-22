// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for the commit-related rules of <see cref="FleetInputValidation.ValidateChange"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetInputValidationCommitTests
{
	#region ValidateChange

	/// <summary>
	/// Verifies that a commit with a timeout (including zero, which means no limit), a read-back window, and every defined save mode is accepted.
	/// </summary>
	/// <param name="saveMode">The save mode.</param>
	[Theory]
	[InlineData(ConfigPushSaveMode.Save)]
	[InlineData(ConfigPushSaveMode.None)]
	[InlineData(ConfigPushSaveMode.SaveIfSupported)]
	public void ValidateChange_CommitSettings_AreValid(ConfigPushSaveMode saveMode)
	{
		// Arrange
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"]) { CommitAfter = true, CommitTimeout = TimeSpan.Zero, CommitReconcileTimeout = TimeSpan.Zero, SaveMode = saveMode };

		// Act & Assert
		Assert.Null(FleetInputValidation.ValidateChange(change));
	}

	/// <summary>
	/// Verifies each rule that rejects commit settings: a negative commit timeout, a negative read-back window, and a save mode that is not defined.
	/// </summary>
	[Fact]
	public void ValidateChange_BrokenCommitSettings_AreRejected()
	{
		// Act & Assert
		Assert.Equal("The commit timeout must not be negative.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(-1) }));
		Assert.Equal("The commit reconcile timeout must not be negative.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { CommitAfter = true, CommitReconcileTimeout = TimeSpan.FromMilliseconds(-1) }));
		Assert.Equal("The save mode is not recognized.", FleetInputValidation.ValidateChange(new ConfigChangeV2(["a"]) { SaveMode = (ConfigPushSaveMode)99 }));
	}

	/// <summary>
	/// Verifies that the commit settings of a change have the documented defaults, so a change that does not mention them behaves like one from before they existed.
	/// </summary>
	[Fact]
	public void ConfigChange_CommitSettings_HaveTheDocumentedDefaults()
	{
		// Act
		ConfigChangeV2 change = new(["a"]);

		// Assert
		Assert.False(change.CommitAfter);
		Assert.Null(change.CommitTimeout);
		Assert.Equal(TimeSpan.FromSeconds(60), change.CommitReconcileTimeout);
		Assert.Equal(ConfigPushSaveMode.Save, change.SaveMode);
	}

	#endregion
}
