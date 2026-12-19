// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Wire-format tests for <see cref="CleanupOrchestrationV2Input"/>: the input is serialized with the converter that writes the orchestration history, compared with a committed golden file,
/// and the golden file is read back the way a replay of a stored history entry would.
/// </summary>
/// <remarks>
/// The sample sets every member to a non-default value, the inherited <see cref="BaseInput.AdditionalData"/> included, so that renaming, retyping or dropping any member changes the JSON and
/// fails the test. A changed golden file is a wire-format change and needs a new orchestration version rather than an edited file.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CleanupOrchestrationV2InputWireTests
{
	private static readonly DateTime _cursor = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

	private static CleanupOrchestrationV2Input CreateInput()
	{
		CleanupOrchestrationV2Input input = new()
		{
			Cursor = _cursor,
			MaxAge = "P30D",
			Frequency = "PT4H",
			Limit = 125,
		};
		input.AdditionalData["Origin"] = "scheduler";
		input.AdditionalData["Attempt"] = 3L;

		return input;
	}

	/// <summary>
	/// Verifies that <see cref="CleanupOrchestrationV2Input"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void CleanupOrchestrationV2Input_Serialized_MatchesGolden()
	{
		// Arrange
		CleanupOrchestrationV2Input sample = CreateInput();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(CleanupOrchestrationV2Input));
	}

	/// <summary>
	/// Verifies that the golden file reads back into every member of <see cref="CleanupOrchestrationV2Input"/>, as a stored history entry is read on replay.
	/// </summary>
	[Fact]
	public void CleanupOrchestrationV2Input_ReadFromGolden_RestoresEveryMember()
	{
		// Arrange & Act
		CleanupOrchestrationV2Input input = WireGolden.ReadGolden<CleanupOrchestrationV2Input>(nameof(CleanupOrchestrationV2Input));

		// Assert
		Assert.Equal(_cursor, input.Cursor);
		Assert.Equal("P30D", input.MaxAge);
		Assert.Equal("PT4H", input.Frequency);
		Assert.Equal(125, input.Limit);
		Assert.Equal("scheduler", input.AdditionalData["Origin"]);
		Assert.Equal(3L, input.AdditionalData["Attempt"]);
	}
}
