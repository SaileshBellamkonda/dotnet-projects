// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

public partial class DefaultDateTimeConverterTests
{
	#region Date Comparison Tests

	/// <summary>
	/// Verifies that two DateTime values converted to the same timezone are equal.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_SameInstant_AreEqual()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime utcTime1 = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime utcTime2 = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result1 = converter.Convert(utcTime1);
		DateTime result2 = converter.Convert(utcTime2);

		// Assert
		Assert.Equal(result1, result2);
		Assert.Equal(0, DateTime.Compare(result1, result2));
	}

	/// <summary>
	/// Verifies that DateTime comparison works correctly across different timezones.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_DifferentTimezones_SameInstant()
	{
		// Arrange
		IDateTimeConverter cstConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		IDateTimeConverter estConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime utcTime = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime cstTime = cstConverter.Convert(utcTime);
		DateTime estTime = estConverter.Convert(utcTime);

		// Assert - Different local times but same instant
		Assert.NotEqual(cstTime.Hour, estTime.Hour);
		Assert.Equal(6, cstTime.Hour);  // CST: UTC-6
		Assert.Equal(7, estTime.Hour);  // EST: UTC-5
										// When converted back to UTC, they should represent the same instant
		Assert.Equal(utcTime, TimeZoneInfo.ConvertTimeToUtc(cstTime, TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time")));
		Assert.Equal(utcTime, TimeZoneInfo.ConvertTimeToUtc(estTime, TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time")));
	}

	/// <summary>
	/// Verifies that DateTime comparison correctly identifies earlier and later times.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_EarlierAndLater_CorrectOrdering()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime earlier = new(2025, 1, 15, 10, 0, 0, DateTimeKind.Utc);
		DateTime later = new(2025, 1, 15, 14, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime earlierConverted = converter.Convert(earlier);
		DateTime laterConverted = converter.Convert(later);

		// Assert
		Assert.True(earlierConverted < laterConverted);
		Assert.True(DateTime.Compare(earlierConverted, laterConverted) < 0);
		Assert.Equal(4, (laterConverted - earlierConverted).Hours);
	}

	/// <summary>
	/// Verifies that DateTimeOffset comparison preserves instant equality.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTimeOffset_SameInstant_AreEqual()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTimeOffset utcOffset1 = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);
		DateTimeOffset utcOffset2 = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		DateTimeOffset result1 = converter.Convert(utcOffset1);
		DateTimeOffset result2 = converter.Convert(utcOffset2);

		// Assert
		Assert.Equal(result1, result2);
		Assert.Equal(result1.UtcDateTime, result2.UtcDateTime);
	}

	/// <summary>
	/// Verifies that DateTimeOffset with different offsets but same UTC time are equal after conversion.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTimeOffset_DifferentOffsets_SameUtcTime()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTimeOffset offset1 = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);        // UTC
		DateTimeOffset offset2 = new(2025, 1, 15, 7, 0, 0, TimeSpan.FromHours(-5)); // EST

		// Act
		DateTimeOffset result1 = converter.Convert(offset1);
		DateTimeOffset result2 = converter.Convert(offset2);

		// Assert - Same UTC instant, same CST offset
		Assert.Equal(result1.UtcDateTime, result2.UtcDateTime);
		Assert.Equal(result1.Offset, result2.Offset);
		Assert.Equal(-6, result1.Offset.TotalHours); // CST: the offset in force in winter
	}

	/// <summary>
	/// Verifies that date comparison works correctly around DST transitions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_AroundDstTransition_MaintainsOrdering()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeDst = new(2025, 3, 9, 7, 30, 0, DateTimeKind.Utc);  // Before DST
		DateTime afterDst = new(2025, 3, 9, 8, 30, 0, DateTimeKind.Utc);   // After DST

		// Act
		DateTime beforeConverted = converter.Convert(beforeDst);
		DateTime afterConverted = converter.Convert(afterDst);

		// Assert - Should maintain chronological order
		Assert.True(beforeConverted < afterConverted);
		Assert.True(DateTime.Compare(beforeConverted, afterConverted) < 0);
	}

	/// <summary>
	/// Verifies that date arithmetic remains consistent across timezone conversions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_DateArithmetic_RemainsConsistent()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime baseTime = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime futureTime = baseTime.AddHours(5);

		// Act
		DateTime baseConverted = converter.Convert(baseTime);
		DateTime futureConverted = converter.Convert(futureTime);

		// Assert
		TimeSpan difference = futureConverted - baseConverted;
		Assert.Equal(5, difference.TotalHours);
	}

	/// <summary>
	/// Verifies comparison of midnight times across timezones.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_MidnightAcrossTimezones_CorrectOrdering()
	{
		// Arrange
		IDateTimeConverter cstConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		IDateTimeConverter pstConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTime utcMidnight = new(2025, 1, 15, 6, 0, 0, DateTimeKind.Utc); // Midnight CST

		// Act
		DateTime cstMidnight = cstConverter.Convert(utcMidnight);
		DateTime pstTime = pstConverter.Convert(utcMidnight);

		// Assert
		Assert.Equal(0, cstMidnight.Hour); // Midnight in CST
		Assert.Equal(22, pstTime.Hour);    // 10 PM previous day in PST (UTC-8)
	}

	/// <summary>
	/// Verifies that ordering is maintained when comparing dates across year boundaries.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTime_AcrossYearBoundary_MaintainsOrdering()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime endOf2024 = new(2024, 12, 31, 23, 0, 0, DateTimeKind.Utc); // 11 PM UTC on Dec 31
		DateTime startOf2025 = new(2025, 1, 1, 6, 0, 0, DateTimeKind.Utc);  // 6 AM UTC on Jan 1 = 1 AM EST Jan 1

		// Act
		DateTime end2024Converted = converter.Convert(endOf2024);
		DateTime start2025Converted = converter.Convert(startOf2025);

		// Assert
		Assert.True(end2024Converted < start2025Converted);
		Assert.Equal(2024, end2024Converted.Year); // 6 PM EST Dec 31
		Assert.Equal(2025, start2025Converted.Year); // 1 AM EST Jan 1
	}

	/// <summary>
	/// Verifies DateTimeOffset ordering with explicit offset comparisons.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Compare_DateTimeOffset_ExplicitOrdering_IsCorrect()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTimeOffset earlier = new(2025, 1, 15, 10, 0, 0, TimeSpan.Zero);
		DateTimeOffset later = new(2025, 1, 15, 14, 0, 0, TimeSpan.Zero);

		// Act
		DateTimeOffset earlierConverted = converter.Convert(earlier);
		DateTimeOffset laterConverted = converter.Convert(later);

		// Assert
		Assert.True(earlierConverted < laterConverted);
		Assert.True(DateTimeOffset.Compare(earlierConverted, laterConverted) < 0);
		Assert.Equal(4, (laterConverted - earlierConverted).Hours);
	}

	#endregion
}
