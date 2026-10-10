// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Unit tests for <see cref="LogEventRangeValidator"/>: <c>Validate</c> for lists of blocks and <c>ValidateEventIds</c> for the
/// ids declared by log methods.
/// </summary>
/// <remarks>
/// <para>
/// The sample log classes in <c>SampleLogs.cs</c> are real <c>[LoggerMessage]</c> and <c>[LocalizedLoggerMessage]</c> classes,
/// compiled by both generators, and each tests one violation in isolation.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item><c>Validate</c>: sorted, overlapping and duplicate-area lists</item>
///   <item><c>ValidateEventIds</c>: missing and duplicate ids, ids outside the blocks, missing and duplicate names</item>
///   <item>Both attribute kinds and non-public methods</item>
///   <item>Argument validation</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LogEventRangeValidatorTests
{
	#region Validate

	/// <summary>
	/// Verifies that a sorted list of disjoint blocks with unique areas has no violations.
	/// </summary>
	[Fact]
	public void Validate_WithAWellFormedList_ReturnsNoViolations()
	{
		// Arrange
		LogEventRange[] ranges = [new("Connections", 1000, 1099), new("Pools", 1100, 1199), new("Queries", 2000, 2999)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that an empty list has no violations.
	/// </summary>
	[Fact]
	public void Validate_WithAnEmptyList_ReturnsNoViolations()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate([]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a list of one block has no violations.
	/// </summary>
	[Fact]
	public void Validate_WithASingleBlock_ReturnsNoViolations()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate([new LogEventRange("Only", 1, 10)]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that blocks that touch but do not share an id, one starting right after the other ends, are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithAdjacentBlocks_ReturnsNoViolations()
	{
		// Arrange
		LogEventRange[] ranges = [new("Left", 1, 5), new("Right", 6, 10)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a list not sorted by first id reports the block that starts lower than its predecessor.
	/// </summary>
	[Fact]
	public void Validate_WithAnUnsortedList_ReportsTheBlockThatStartsLower()
	{
		// Arrange
		LogEventRange[] ranges = [new("Pools", 1100, 1199), new("Connections", 1000, 1099)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("Range 'Connections' (1000-1099) is declared after 'Pools' (1100-1199) but starts lower; keep the list sorted by first id.", violation);
	}

	/// <summary>
	/// Verifies that overlapping blocks are reported with both areas and their bounds.
	/// </summary>
	[Fact]
	public void Validate_WithOverlappingBlocks_ReportsTheOverlap()
	{
		// Arrange
		LogEventRange[] ranges = [new("Connections", 1000, 1150), new("Pools", 1100, 1199)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("Range 'Pools' (1100-1199) overlaps 'Connections' (1000-1150).", violation);
	}

	/// <summary>
	/// Verifies that blocks sharing a single id are reported as overlapping.
	/// </summary>
	[Fact]
	public void Validate_WithTouchingBlocks_ReportsTheOverlap()
	{
		// Arrange
		LogEventRange[] ranges = [new("Left", 1, 5), new("Right", 5, 10)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("overlaps", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that blocks with the same first id are reported as overlapping, not as unsorted.
	/// </summary>
	[Fact]
	public void Validate_WithBlocksStartingAtTheSameId_ReportsTheOverlap()
	{
		// Arrange
		LogEventRange[] ranges = [new("Left", 10, 20), new("Right", 10, 30)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("overlaps", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a block inside its predecessor is reported as an overlap.
	/// </summary>
	[Fact]
	public void Validate_WithANestedBlock_ReportsTheOverlap()
	{
		// Arrange
		LogEventRange[] ranges = [new("Outer", 1, 100), new("Inner", 20, 30)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("Range 'Inner' (20-30) overlaps 'Outer' (1-100).", violation);
	}

	/// <summary>
	/// Verifies that a block inside an earlier block that is not its predecessor is reported against that block.
	/// </summary>
	[Fact]
	public void Validate_WithABlockInsideAnEarlierOne_ReportsEveryOverlapWithIt()
	{
		// Arrange
		LogEventRange[] ranges = [new("A", 1, 100), new("B", 10, 20), new("C", 30, 40)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		Assert.Equal(["Range 'B' (10-20) overlaps 'A' (1-100).", "Range 'C' (30-40) overlaps 'A' (1-100)."], violations);
	}

	/// <summary>
	/// Verifies the current behavior for an unsorted list whose blocks also overlap: only the sorting violation is reported for
	/// that pair, because the overlap is checked in the other branch.
	/// </summary>
	[Fact]
	public void Validate_WithAnUnsortedAndOverlappingPair_ReportsOnlyTheSortingViolation()
	{
		// Arrange
		LogEventRange[] ranges = [new("Late", 100, 200), new("Early", 50, 150)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("starts lower", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an area name used twice is reported once for the second declaration.
	/// </summary>
	[Fact]
	public void Validate_WithADuplicateAreaName_ReportsTheDuplicate()
	{
		// Arrange
		LogEventRange[] ranges = [new("Connections", 1000, 1099), new("Connections", 1100, 1199)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("Area 'Connections' is declared more than once.", violation);
	}

	/// <summary>
	/// Verifies that area names are compared case sensitively.
	/// </summary>
	[Fact]
	public void Validate_WithAreaNamesThatDifferOnlyByCase_ReturnsNoViolations()
	{
		// Arrange
		LogEventRange[] ranges = [new("Connections", 1000, 1099), new("connections", 1100, 1199)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a duplicate area and an overlap in the same list are both reported.
	/// </summary>
	[Fact]
	public void Validate_WithADuplicateAreaAndAnOverlap_ReportsBothViolations()
	{
		// Arrange
		LogEventRange[] ranges = [new("Same", 1, 10), new("Same", 5, 20)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("Area 'Same' is declared more than once.", violations);
		Assert.Contains(violations, violation => violation.Contains("overlaps", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that every violation of a longer list is reported, not only the first.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsEveryViolation()
	{
		// Arrange
		LogEventRange[] ranges = [new("A", 100, 200), new("B", 150, 250), new("C", 10, 20), new("A", 300, 400)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		Assert.Equal(3, violations.Count);
		Assert.Contains(violations, violation => violation.Contains("'B'", StringComparison.Ordinal) && violation.Contains("overlaps", StringComparison.Ordinal));
		Assert.Contains(violations, violation => violation.Contains("'C'", StringComparison.Ordinal) && violation.Contains("starts lower", StringComparison.Ordinal));
		Assert.Contains("Area 'A' is declared more than once.", violations);
	}

	/// <summary>
	/// Verifies that derived blocks are validated like base blocks.
	/// </summary>
	[Fact]
	public void Validate_WithDerivedBlocks_ValidatesThemByTheirBounds()
	{
		// Arrange
		DerivedLogEventRange[] ranges = [new("Left", 1, 10, "team-a"), new("Right", 5, 20, "team-b")];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.Validate(ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Contains("overlaps", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a null list throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void Validate_WithANullList_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LogEventRangeValidator.Validate(null!));

		// Assert
		Assert.Equal("ranges", exception.ParamName);
	}

	#endregion

	#region ValidateEventIds - valid declarations

	/// <summary>
	/// Verifies that a class whose methods, one of each attribute kind, have explicit in-range ids and unique names is accepted.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithAWellFormedLogClass_ReturnsNoViolations()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(ValidSampleLog)], SampleLogs.Ranges);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a type with no log methods is fine.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithATypeThatHasNoLogMethods_ReturnsNoViolations()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(NoLogMethodsSample)], SampleLogs.Ranges);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that an empty list of types has no violations.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithNoTypes_ReturnsNoViolations()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([], SampleLogs.Ranges);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the first and the last id of a block are accepted: the boundaries are inclusive.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithIdsAtTheBlockBoundaries_ReturnsNoViolations()
	{
		// Arrange
		LogEventRange[] ranges = [new("Boundaries", 1000, 1001)];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(ValidSampleLog)], ranges);

		// Assert
		Assert.Empty(violations);
	}

	#endregion

	#region ValidateEventIds - violations

	/// <summary>
	/// Verifies that methods without an explicit id are reported for both attribute kinds, so neither attribute is skipped.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithMethodsWithoutAnExplicitId_ReportsBothAttributeKinds()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(MissingIdSampleLog)], SampleLogs.Ranges);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("GoldBull.Logging.MissingIdSampleLog.Standard has no explicit event id.", violations);
		Assert.Contains("GoldBull.Logging.MissingIdSampleLog.Localized has no explicit event id.", violations);
	}

	/// <summary>
	/// Verifies that an id used by two types is reported on the second one and names the first as the owner.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithAnIdSharedByTwoTypes_ReportsTheSecondUse()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(DuplicateIdFirstSampleLog), typeof(DuplicateIdSecondSampleLog)], SampleLogs.Ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("GoldBull.Logging.DuplicateIdSecondSampleLog.Method reuses event id 1020, already used by GoldBull.Logging.DuplicateIdFirstSampleLog.Method.", violation);
	}

	/// <summary>
	/// Verifies that the owner of a shared id is the type listed first.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithTheTypesInTheOtherOrder_ReportsTheOtherTypeAsTheSecondUse()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(DuplicateIdSecondSampleLog), typeof(DuplicateIdFirstSampleLog)], SampleLogs.Ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("GoldBull.Logging.DuplicateIdFirstSampleLog.Method reuses event id 1020, already used by GoldBull.Logging.DuplicateIdSecondSampleLog.Method.", violation);
	}

	/// <summary>
	/// Verifies that an id that no block contains is reported.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithAnIdOutsideEveryBlock_ReportsIt()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(OutsideRangeSampleLog)], SampleLogs.Ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("GoldBull.Logging.OutsideRangeSampleLog.Method uses event id 2000, which is outside every declared range.", violation);
	}

	/// <summary>
	/// Verifies that every explicit id is outside every block when the list of blocks is empty.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithNoBlocks_ReportsEveryExplicitId()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(ValidSampleLog)], []);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.All(violations, violation => Assert.Contains("outside every declared range", violation, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a method without an event name is reported.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithAMissingEventName_ReportsIt()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(MissingNameSampleLog)], SampleLogs.Ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("GoldBull.Logging.MissingNameSampleLog.Method has no event name.", violation);
	}

	/// <summary>
	/// Verifies that an event name used by two types is reported on the second one, across the two attribute kinds.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithANameSharedByTwoTypes_ReportsTheSecondUse()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(DuplicateNameFirstSampleLog), typeof(DuplicateNameSecondSampleLog)], SampleLogs.Ranges);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal("GoldBull.Logging.DuplicateNameSecondSampleLog.Method reuses event name 'SharedName', already used by GoldBull.Logging.DuplicateNameFirstSampleLog.Method.", violation);
	}

	/// <summary>
	/// Verifies that private and internal methods are inspected, for both attribute kinds.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithNonPublicMethods_InspectsThem()
	{
		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds([typeof(NonPublicSampleLog)], SampleLogs.Ranges);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.Contains("GoldBull.Logging.NonPublicSampleLog.Hidden uses event id 3000, which is outside every declared range.", violations);
		Assert.Contains("GoldBull.Logging.NonPublicSampleLog.Internal uses event id 3001, which is outside every declared range.", violations);
	}

	/// <summary>
	/// Verifies that violations of several types are collected in one pass.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithSeveralLogClasses_CollectsEveryViolation()
	{
		// Arrange
		Type[] types =
		[
			typeof(ValidSampleLog),
			typeof(MissingIdSampleLog),
			typeof(DuplicateIdFirstSampleLog),
			typeof(DuplicateIdSecondSampleLog),
			typeof(OutsideRangeSampleLog),
			typeof(MissingNameSampleLog),
			typeof(DuplicateNameFirstSampleLog),
			typeof(DuplicateNameSecondSampleLog),
			typeof(NonPublicSampleLog),
			typeof(NoLogMethodsSample)
		];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds(types, SampleLogs.Ranges);

		// Assert
		Assert.Equal(8, violations.Count);
	}

	#endregion

	#region ValidateEventIds - argument validation

	/// <summary>
	/// Verifies that a null list of types throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithNullTypes_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LogEventRangeValidator.ValidateEventIds(null!, SampleLogs.Ranges));

		// Assert
		Assert.Equal("logTypes", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a null list of blocks throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void ValidateEventIds_WithNullRanges_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => LogEventRangeValidator.ValidateEventIds([typeof(ValidSampleLog)], null!));

		// Assert
		Assert.Equal("ranges", exception.ParamName);
	}

	#endregion
}
