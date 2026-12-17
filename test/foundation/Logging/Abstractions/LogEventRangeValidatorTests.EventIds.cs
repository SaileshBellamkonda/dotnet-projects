// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

public partial class LogEventRangeValidatorTests
{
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
