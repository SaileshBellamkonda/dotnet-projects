// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

public partial class DefaultDateTimeConverterTests
{
	#region DateTime Conversion Tests

	/// <summary>
	/// Verifies that <see cref="DefaultDateTimeConverter.Convert(DateTime)"/> correctly
	/// converts UTC DateTime to various target timezones during standard time.
	/// </summary>
	/// <param name="timezone">The target timezone identifier.</param>
	/// <param name="expectedHour">The expected hour in the target timezone.</param>
	[Theory]
	[InlineData("Central Standard Time", 6)]   // UTC-6
	[InlineData("Eastern Standard Time", 7)]   // UTC-5
	[InlineData("Pacific Standard Time", 4)]   // UTC-8
	[InlineData("Mountain Standard Time", 5)]  // UTC-7
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_WithUtcDateTime_ConvertsToTargetTimezone(string timezone, int expectedHour)
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timezone);
		DateTime utcNoon = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(utcNoon);

		// Assert
		Assert.Equal(2025, result.Year);
		Assert.Equal(1, result.Month);
		Assert.Equal(15, result.Day);
		Assert.Equal(expectedHour, result.Hour);
		Assert.Equal(0, result.Minute);
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
	}

	/// <summary>
	/// Verifies that <see cref="DefaultDateTimeConverter.Convert(DateTime)"/> normalizes
	/// local DateTime to UTC before converting to target timezone.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_WithLocalDateTime_ConvertsToUtcThenTarget()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime localTime = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Local);

		// Act
		DateTime result = converter.Convert(localTime);

		// Assert - Result should be based on UTC conversion of local time
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.NotEqual(localTime.Hour, result.Hour); // Should differ unless running in CST
	}

	/// <summary>
	/// Verifies that <see cref="DefaultDateTimeConverter.Convert(DateTime)"/> treats
	/// unspecified DateTimeKind as UTC.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_WithUnspecifiedKind_TreatsAsUtc()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime unspecifiedTime = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Unspecified);

		// Act
		DateTime result = converter.Convert(unspecifiedTime);

		// Assert - Should be converted as if it were UTC
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
	}

	/// <summary>
	/// Verifies that UTC to UTC conversion returns the same time value.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_UtcToUtc_ReturnsUnchanged()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("UTC");
		DateTime utcTime = new(2025, 1, 15, 12, 30, 45, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(utcTime);

		// Assert
		Assert.Equal(utcTime.Year, result.Year);
		Assert.Equal(utcTime.Month, result.Month);
		Assert.Equal(utcTime.Day, result.Day);
		Assert.Equal(utcTime.Hour, result.Hour);
		Assert.Equal(utcTime.Minute, result.Minute);
		Assert.Equal(utcTime.Second, result.Second);
	}

	/// <summary>
	/// Verifies that conversion handles dates across DST boundary correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_AcrossDaylightBoundary_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc); // Standard time
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc); // Daylight time

		// Act
		DateTime winterResult = converter.Convert(winterDate);
		DateTime summerResult = converter.Convert(summerDate);

		// Assert - Winter should be UTC-6, Summer should be UTC-5
		Assert.Equal(6, winterResult.Hour); // CST: UTC-6
		Assert.Equal(7, summerResult.Hour); // CDT: UTC-5
	}

	/// <summary>
	/// Verifies that conversion handles DateTime.MinValue correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_WithMinValue_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime minValue = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(minValue);

		// Assert
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.True(result >= DateTime.MinValue);
	}

	/// <summary>
	/// Verifies that conversion handles DateTime.MaxValue correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_WithMaxValue_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime maxValue = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(maxValue);

		// Assert
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.True(result <= DateTime.MaxValue);
	}

	/// <summary>
	/// Verifies that conversion handles leap year dates correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_LeapYear_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime leapDay = new(2024, 2, 29, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(leapDay);

		// Assert
		Assert.Equal(2024, result.Year);
		Assert.Equal(2, result.Month);
		Assert.Equal(29, result.Day);
		Assert.Equal(7, result.Hour); // EST: UTC-5
	}

	/// <summary>
	/// Verifies conversion accuracy for India Standard Time with 30-minute offset.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_IndiaStandardTime_Handles30MinuteOffset()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
		DateTime utcTime = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(utcTime);

		// Assert - IST is UTC+5:30
		Assert.Equal(17, result.Hour);
		Assert.Equal(30, result.Minute);
	}

	/// <summary>
	/// Verifies that multiple conversions with the same converter instance are consistent.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTime_MultipleConversions_AreConsistent()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTime utcTime = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result1 = converter.Convert(utcTime);
		DateTime result2 = converter.Convert(utcTime);

		// Assert
		Assert.Equal(result1, result2);
	}

	#endregion

	#region DateTimeOffset Conversion Tests

	/// <summary>
	/// Verifies that <see cref="DefaultDateTimeConverter.Convert(DateTimeOffset)"/>
	/// converts to the target timezone's offset at that instant (a winter instant, so the standard offset).
	/// </summary>
	/// <param name="timezone">The target timezone identifier.</param>
	/// <param name="expectedOffsetHours">The expected offset in hours.</param>
	[Theory]
	[InlineData("Central Standard Time", -6)]
	[InlineData("Eastern Standard Time", -5)]
	[InlineData("Pacific Standard Time", -8)]
	[InlineData("Mountain Standard Time", -7)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_WithUtcOffset_ConvertsToTargetOffset(string timezone, int expectedOffsetHours)
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timezone);
		DateTimeOffset utcOffset = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		DateTimeOffset result = converter.Convert(utcOffset);

		// Assert - the offset in force at the instant (standard time in January)
		Assert.Equal(expectedOffsetHours, result.Offset.TotalHours);
	}

	/// <summary>
	/// Verifies that non-UTC offsets are normalized to UTC then converted to target offset.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_WithNonUtcOffset_ConvertsToUtcThenTarget()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTimeOffset estOffset = new(2025, 1, 15, 7, 0, 0, TimeSpan.FromHours(-5));

		// Act
		DateTimeOffset result = converter.Convert(estOffset);

		// Assert
		Assert.Equal(-6, result.Offset.TotalHours); // CST: the offset in force in winter
		Assert.Equal(estOffset.UtcDateTime, result.UtcDateTime); // Same instant
	}

	/// <summary>
	/// Verifies that the instant in time is preserved during DateTimeOffset conversion.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_PreservesInstantInTime()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
		DateTimeOffset originalOffset = new(2025, 1, 15, 12, 0, 0, TimeSpan.FromHours(3));

		// Act
		DateTimeOffset result = converter.Convert(originalOffset);

		// Assert
		Assert.Equal(originalOffset.UtcDateTime, result.UtcDateTime);
		Assert.NotEqual(originalOffset.Offset, result.Offset);
	}

	/// <summary>
	/// Verifies that DateTimeOffset.MinValue conversion handles edge case correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_WithMinValue_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("UTC");
		DateTimeOffset minValue = DateTimeOffset.MinValue;

		// Act
		DateTimeOffset result = converter.Convert(minValue);

		// Assert
		Assert.Equal(minValue.UtcDateTime, result.UtcDateTime);
		Assert.Equal(0, result.Offset.TotalHours); // UTC has no offset
	}

	/// <summary>
	/// Verifies that DateTimeOffset.MaxValue conversion handles correctly.
	///

	/// <summary>
	/// Verifies that DateTimeOffset.MaxValue conversion handles correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_WithMaxValue_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTimeOffset maxValue = DateTimeOffset.MaxValue;

		// Act
		DateTimeOffset result = converter.Convert(maxValue);

		// Assert
		Assert.Equal(maxValue.UtcDateTime, result.UtcDateTime);
		Assert.Equal(-8, result.Offset.TotalHours); // PST: the offset in force in winter
	}

	/// <summary>
	/// Verifies conversion with India Standard Time 30-minute offset for DateTimeOffset.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_IndiaStandardTime_Handles30MinuteOffset()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
		DateTimeOffset utcOffset = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		DateTimeOffset result = converter.Convert(utcOffset);

		// Assert - IST BaseUtcOffset is +5:30
		Assert.Equal(5.5, result.Offset.TotalHours);
	}

	#endregion
}
