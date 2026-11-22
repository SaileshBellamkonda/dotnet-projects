// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Unit tests verifying that the members added for commit-model platforms round-trip through
/// <see cref="JsonPayloadSerializer"/>, which the engine uses for workflow inputs and outputs, and that a payload
/// written before they existed still reads with their defaults.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitPushDtoTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

	#region Round trips

	/// <summary>
	/// Verifies that the commit members of a change and of a result survive a round trip.
	/// </summary>
	[Fact]
	public void CommitMembers_RoundTrip()
	{
		// Arrange
		ConfigChangeV2 change = new(["x"]) { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(90), CommitReconcileTimeout = TimeSpan.FromMinutes(3), SaveMode = ConfigPushSaveMode.SaveIfSupported };
		ConfigPushResultV2 result = new("r1", ConfigPushOutcome.Unknown) { ErrorCode = DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, Committed = true, CommitReconciled = true, SaveUnsupported = true };

		// Act
		ConfigChangeV2 changeResult = RoundTrip(change);
		ConfigPushResultV2 resultResult = RoundTrip(result);

		// Assert
		Assert.Equal((true, TimeSpan.FromSeconds(90), TimeSpan.FromMinutes(3), ConfigPushSaveMode.SaveIfSupported), (changeResult.CommitAfter, changeResult.CommitTimeout, changeResult.CommitReconcileTimeout, changeResult.SaveMode));
		Assert.Equal(ConfigPushOutcome.Unknown, resultResult.Outcome);
		Assert.Equal((true, true, true), (resultResult.Committed, resultResult.CommitReconciled, resultResult.SaveUnsupported));
	}

	/// <summary>
	/// Verifies that the outcomes and the save mode keep their published numbers, so a stored history written before the additions still reads the same.
	/// </summary>
	[Fact]
	public void Enums_KeepTheirNumbersAndAppendTheNewValues()
	{
		// Assert
		Assert.Equal([0, 1, 2, 3, 4, 5], Enum.GetValues<ConfigPushOutcome>().Select(static value => (int)value).Order());
		Assert.Equal((0, 1, 2, 3), ((int)ConfigPushOutcome.Applied, (int)ConfigPushOutcome.AlreadyApplied, (int)ConfigPushOutcome.RolledBack, (int)ConfigPushOutcome.Failed));
		Assert.Equal((0, 1, 2), ((int)ConfigPushSaveMode.Save, (int)ConfigPushSaveMode.None, (int)ConfigPushSaveMode.SaveIfSupported));
	}

	/// <summary>
	/// Verifies that a change and a result serialized before the commit members existed deserialize with the defaults, so an in-flight workflow (and a continue-as-new input) keeps its meaning.
	/// </summary>
	[Fact]
	public void PayloadsWithoutTheCommitMembers_ReadWithTheDefaults()
	{
		// Arrange: camelCase, string enums, no commit-related properties at all -- the shape a payload written before they existed would have.
		string changeJson = """{"commands":["x"],"saveMode":"None","backupBeforeChange":true,"captureAfterChange":true}""";
		string resultJson = """{"deviceName":"r1","outcome":"Applied","changeApplied":true,"saved":true}""";

		// Act
		ConfigChangeV2 change = (ConfigChangeV2)_serializer.Deserialize(changeJson, typeof(ConfigChangeV2))!;
		ConfigPushResultV2 result = (ConfigPushResultV2)_serializer.Deserialize(resultJson, typeof(ConfigPushResultV2))!;

		// Assert
		Assert.Equal(ConfigPushSaveMode.None, change.SaveMode);
		Assert.False(change.CommitAfter);
		Assert.Null(change.CommitTimeout);
		Assert.Equal(TimeSpan.FromSeconds(60), change.CommitReconcileTimeout);
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.Saved);
		Assert.False(result.Committed);
		Assert.False(result.CommitReconciled);
		Assert.False(result.SaveUnsupported);
	}

	#endregion
}
