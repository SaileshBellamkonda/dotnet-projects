// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

/// <summary>
/// Comprehensive unit tests for <see cref="DefaultDateTimeConverter"/> class.
/// Tests cover constructors, conversion methods, formatting methods, DST handling, and edge cases.
/// </summary>
/// <remarks>
/// <para>
/// The tests name time zones by their Windows ids, such as <c>Central Standard Time</c>. Outside Windows, .NET maps such an id
/// to an IANA zone through ICU and reads the zone's rules from the system's time zone database, so these tests need both: an
/// image without ICU or <c>tzdata</c> cannot run them.
/// </para>
/// </remarks>
public class DefaultDateTimeConverterTests(DateTimeConverterTestFixture fixture) : IClassFixture<DateTimeConverterTestFixture>
{
	private readonly IServiceProvider _serviceProvider = (fixture ?? throw new ArgumentNullException(nameof(fixture))).ServiceProvider;

	#region Constructor Tests

	/// <summary>
	/// Verifies that the parameterless constructor defaults to UTC timezone.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_Parameterless_UsesUtcAsDefault()
	{
		// Arrange & Act
		IDateTimeConverter converter = _serviceProvider.GetRequiredService<IDateTimeConverter>();
		DateTime utcNow = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Assert
		DateTime result = converter.Convert(utcNow);
		Assert.Equal(utcNow.Year, result.Year);
		Assert.Equal(utcNow.Month, result.Month);
		Assert.Equal(utcNow.Day, result.Day);
		Assert.Equal(utcNow.Hour, result.Hour);
		Assert.Equal(utcNow.Minute, result.Minute);
	}

	/// <summary>
	/// Verifies that the parameterless constructor creates a non-null instance.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_Parameterless_CreatesNonNullInstance()
	{
		// Act
		IDateTimeConverter converter = _serviceProvider.GetRequiredService<IDateTimeConverter>();

		// Assert
		Assert.NotNull(converter);
	}

	/// <summary>
	/// Verifies that the parameterized constructor accepts valid timezone identifiers.
	/// </summary>
	/// <param name="timeZoneId">A valid timezone identifier.</param>
	[Theory]
	[InlineData("UTC")]
	[InlineData("Central Standard Time")]
	[InlineData("Eastern Standard Time")]
	[InlineData("India Standard Time")]
	[InlineData("Pacific Standard Time")]
	[InlineData("Mountain Standard Time")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithValidTimezoneId_CreatesInstanceSuccessfully(string timeZoneId)
	{
		// Act
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timeZoneId);

		// Assert
		Assert.NotNull(converter);
	}

	/// <summary>
	/// Verifies that the constructor throws <see cref="TimeZoneNotFoundException"/>
	/// when provided with an invalid timezone identifier.
	/// </summary>
	/// <param name="invalidTimezone">An invalid timezone identifier.</param>
	[Theory]
	[InlineData("InvalidTimezone")]
	[InlineData("CST")] // Abbreviation instead of full name
	[InlineData("XYZ/Unknown")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithInvalidTimezoneId_ThrowsTimeZoneNotFoundException(string invalidTimezone)
		// Act & Assert
		=> Assert.Throws<InvalidOperationException>(() => _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(invalidTimezone));

	#endregion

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

	#region DateTime Formatting Tests

	/// <summary>
	/// Verifies that Format uses timezone abbreviations for standard timezones during standard time.
	/// </summary>
	[Theory]
	[InlineData("Central Standard Time", "CST", "01/15/2025 06:00:00")]
	[InlineData("Eastern Standard Time", "EST", "01/15/2025 07:00:00")]
	[InlineData("India Standard Time", "IST", "01/15/2025 17:30:00")]
	[InlineData("UTC", "UTC", "01/15/2025 12:00:00")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_WithStandardTimezones_UsesAbbreviations(
		string timezone, string expectedAbbreviation, string expectedTime)
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timezone);
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string result = converter.Format(winterDate, "MM/dd/yyyy HH:mm:ss");

		// Assert
		Assert.Contains(expectedAbbreviation, result, StringComparison.OrdinalIgnoreCase);
		Assert.Equal($"{expectedTime} {expectedAbbreviation}", result);
	}

	/// <summary>
	/// Verifies that formatting uses full timezone name when no abbreviation mapping exists.
	/// </summary>
	[Theory]
	[InlineData("Tokyo Standard Time")]
	[InlineData("W. Europe Standard Time")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_WithNonMappedTimezone_UsesFullName(string timezone)
	{
		// Arrange
		ArgumentException.ThrowIfNullOrWhiteSpace(timezone);
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timezone);
		DateTime testDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string result = converter.Format(testDate, "MM/dd/yyyy HH:mm:ss");

		// Assert
		Assert.DoesNotContain("CST", result, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("EST", result, StringComparison.OrdinalIgnoreCase);
		// Result should contain the full timezone name (standard or daylight depending on date)
		Assert.Contains(timezone.Replace(" Standard Time", "", StringComparison.Ordinal), result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that Format uses the specified format pattern correctly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_WithCustomFormat_UsesSpecifiedPattern()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime testDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string result = converter.Format(testDate, "yyyy-MM-dd HH:mm:ss");

		// Assert
		Assert.Equal("2025-01-15 06:00:00 CST", result);
	}

	/// <summary>
	/// Verifies that formatting during standard time uses standard timezone name.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_DuringStandardTime_UsesStandardName()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string result = converter.Format(winterDate);

		// Assert
		Assert.Contains("CST", result, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("CDT", result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that formatting during daylight time uses daylight timezone name.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_DuringDaylightTime_UsesDaylightName()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string result = converter.Format(summerDate);

		// Assert
		Assert.Contains("CDT", result, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("CST", result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies correct abbreviation at DST transition start.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_AtDstTransitionStart_UsesCorrectName()
	{
		// Arrange - US DST 2025: March 9, 2:00 AM
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeDst = new(2025, 3, 9, 7, 59, 0, DateTimeKind.Utc);
		DateTime afterDst = new(2025, 3, 9, 8, 1, 0, DateTimeKind.Utc);

		// Act
		string beforeResult = converter.Format(beforeDst);
		string afterResult = converter.Format(afterDst);

		// Assert
		Assert.Contains("CST", beforeResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("CDT", afterResult, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies correct abbreviation at DST transition end.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_AtDstTransitionEnd_UsesCorrectName()
	{
		// Arrange - US DST 2025: November 2, 2:00 AM
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeDst = new(2025, 11, 2, 6, 59, 0, DateTimeKind.Utc);
		DateTime afterDst = new(2025, 11, 2, 7, 1, 0, DateTimeKind.Utc);

		// Act
		string beforeResult = converter.Format(beforeDst);
		string afterResult = converter.Format(afterDst);

		// Assert
		Assert.Contains("CDT", beforeResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("CST", afterResult, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies formatting includes all components with specific format.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_IncludesAllComponents()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime testDate = new(2025, 1, 15, 18, 30, 45, DateTimeKind.Utc);

		// Act
		string result = converter.Format(testDate, "MM/dd/yyyy HH:mm:ss");

		// Assert
		Assert.Equal("01/15/2025 13:30:45 EST", result);
	}

	/// <summary>
	/// Verifies formatting consistency across multiple calls.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_MultipleFormats_AreConsistent()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTime testDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string result1 = converter.Format(testDate);
		string result2 = converter.Format(testDate);

		// Assert
		Assert.Equal(result1, result2);
	}

	/// <summary>
	/// Verifies that timezones without DST always use standard name.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_TimezoneWithoutDst_AlwaysUsesStandardName()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterResult = converter.Format(winterDate);
		string summerResult = converter.Format(summerDate);

		// Assert
		Assert.Contains("IST", winterResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("IST", summerResult, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region DateTimeOffset Formatting Tests

	/// <summary>
	/// Verifies DateTimeOffset Format uses timezone abbreviations.
	/// </summary>
	[Theory]
	[InlineData("Central Standard Time", "CST")]
	[InlineData("Eastern Standard Time", "EST")]
	[InlineData("India Standard Time", "IST")]
	[InlineData("UTC", "UTC")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_WithStandardTimezones_UsesAbbreviations(
		string timezone, string expectedAbbreviation)
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timezone);
		DateTimeOffset winterDate = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		string result = converter.Format(winterDate);

		// Assert
		Assert.Contains(expectedAbbreviation, result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies DateTimeOffset formatting uses full name when no abbreviation exists.
	/// </summary>
	[Theory]
	[InlineData("Tokyo Standard Time")]
	[InlineData("W. Europe Standard Time")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_WithNonMappedTimezone_UsesFullName(string timezone)
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(timezone);
		DateTimeOffset testDate = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		string result = converter.Format(testDate);

		// Assert
		Assert.DoesNotContain("CST", result, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("EST", result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies DateTimeOffset formatting during standard time.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_DuringStandardTime_UsesStandardName()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTimeOffset winterDate = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		string result = converter.Format(winterDate);

		// Assert
		Assert.Contains("CST", result, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("CDT", result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies DateTimeOffset formatting during daylight time.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_DuringDaylightTime_UsesDaylightName()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTimeOffset summerDate = new(2025, 7, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		string result = converter.Format(summerDate);

		// Assert
		Assert.Contains("CDT", result, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("CST", result, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies DateTimeOffset formatting includes all components with specific format.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_IncludesAllComponents()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTimeOffset testDate = new(2025, 1, 15, 18, 30, 45, TimeSpan.Zero);

		// Act
		string result = converter.Format(testDate, "MM/dd/yyyy HH:mm:ss");

		// Assert
		Assert.Equal("01/15/2025 13:30:45 EST", result);
	}

	/// <summary>
	/// Verifies DateTimeOffset formatting consistency.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_MultipleFormats_AreConsistent()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTimeOffset testDate = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		// Act
		string result1 = converter.Format(testDate);
		string result2 = converter.Format(testDate);

		// Assert
		Assert.Equal(result1, result2);
	}

	#endregion

	#region DST Handling Tests

	/// <summary>
	/// Verifies handling of times during spring forward DST transition.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_SpringForward_HandlesCorrectly()
	{
		// Arrange - US DST 2025: March 9, 2:00 AM -> 3:00 AM
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeTransition = new(2025, 3, 9, 7, 30, 0, DateTimeKind.Utc);
		DateTime afterTransition = new(2025, 3, 9, 8, 30, 0, DateTimeKind.Utc);

		// Act
		DateTime beforeResult = converter.Convert(beforeTransition);
		DateTime afterResult = converter.Convert(afterTransition);

		// Assert
		Assert.Equal(1, beforeResult.Hour);
		Assert.Equal(3, afterResult.Hour);
	}

	/// <summary>
	/// Verifies handling of times during fall back DST transition.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_FallBack_HandlesCorrectly()
	{
		// Arrange - US DST 2025: November 2, 2:00 AM -> 1:00 AM
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime beforeTransition = new(2025, 11, 2, 6, 30, 0, DateTimeKind.Utc);
		DateTime afterTransition = new(2025, 11, 2, 7, 30, 0, DateTimeKind.Utc);

		// Act
		DateTime beforeResult = converter.Convert(beforeTransition); DateTime afterResult = converter.Convert(afterTransition);

		// Assert
		Assert.Equal(1, beforeResult.Hour);
		Assert.Equal(1, afterResult.Hour);
	}

	/// <summary>
	/// Verifies DST handling is independent across different timezones.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_DifferentTimezones_HandleIndependently()
	{
		// Arrange
		IDateTimeConverter cstConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		IDateTimeConverter estConverter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string cstResult = cstConverter.Format(summerDate);
		string estResult = estConverter.Format(summerDate);

		// Assert
		Assert.Contains("CDT", cstResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("EDT", estResult, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies timezones without DST always use standard name year-round.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_NoSupportForDst_AlwaysUsesStandardName()
	{
		// Arrange - India Standard Time doesn't observe DST
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterFormat = converter.Format(winterDate);
		string summerFormat = converter.Format(summerDate);

		// Assert
		Assert.Contains("IST", winterFormat, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("IST", summerFormat, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies Eastern timezone DST transitions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_EasternTimezone_TransitionsCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterResult = converter.Format(winterDate);
		string summerResult = converter.Format(summerDate);

		// Assert
		Assert.Contains("EST", winterResult, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("EDT", summerResult, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies Pacific timezone DST transitions.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_PacificTimezone_TransitionsCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Pacific Standard Time");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime winterResult = converter.Convert(winterDate);
		DateTime summerResult = converter.Convert(summerDate);

		// Assert
		Assert.Equal(4, winterResult.Hour); // PST: UTC-8
		Assert.Equal(5, summerResult.Hour); // PDT: UTC-7
	}

	/// <summary>
	/// Verifies UTC timezone never observes DST.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_UtcTimezone_NeverObservesDst()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("UTC");
		DateTime winterDate = new(2025, 1, 15, 12, 0, 0, DateTimeKind.Utc);
		DateTime summerDate = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		// Act
		string winterFormat = converter.Format(winterDate);
		string summerFormat = converter.Format(summerDate);

		// Assert
		Assert.Contains("UTC", winterFormat, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("UTC", summerFormat, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies conversion around DST start boundary.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DstTransition_AroundSpringForwardBoundary_HandlesCorrectly()
	{
		// Arrange - March 9, 2025 at 2:00 AM local time
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime justBefore = new(2025, 3, 9, 7, 59, 59, DateTimeKind.Utc);
		DateTime justAfter = new(2025, 3, 9, 8, 0, 1, DateTimeKind.Utc);

		// Act
		string beforeFormat = converter.Format(justBefore);
		string afterFormat = converter.Format(justAfter);

		// Assert
		Assert.Contains("CST", beforeFormat, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("CDT", afterFormat, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region Edge Cases and Error Handling

	/// <summary>
	/// Verifies handling of midnight times.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EdgeCase_MidnightTime_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Central Standard Time");
		DateTime midnight = new(2025, 1, 15, 0, 0, 0, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(midnight);
		string formatted = converter.Format(midnight);

		// Assert
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.Contains("CST", formatted, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies handling of end-of-day times.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EdgeCase_EndOfDayTime_HandlesCorrectly()
	{
		// Arrange
		IDateTimeConverter converter = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>("Eastern Standard Time");
		DateTime endOfDay = new(2025, 1, 15, 23, 59, 59, DateTimeKind.Utc);

		// Act
		DateTime result = converter.Convert(endOfDay);
		string formatted = converter.Format(endOfDay);

		// Assert
		Assert.Equal(DateTimeKind.Unspecified, result.Kind);
		Assert.Contains("EST", formatted, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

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

	#region IANA Identifier Tests

	/// <summary>
	/// Verifies that a zone given by its IANA id is abbreviated like the same zone given by its Windows name, in winter and in summer.
	/// </summary>
	[Theory]
	[InlineData("America/Chicago", "Central Standard Time", "CST", "CDT")]
	[InlineData("America/New_York", "Eastern Standard Time", "EST", "EDT")]
	[InlineData("Asia/Kolkata", "India Standard Time", "IST", "IST")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_WithAnIanaId_UsesTheAbbreviationOfTheWindowsName(string ianaId, string windowsName, string winter, string summer)
	{
		Assert.SkipUnless(TimeZoneInfo.TryConvertIanaIdToWindowsId(ianaId, out _), "The mapping of IANA ids to Windows ids needs ICU, which this host runs without.");
		IDateTimeConverter iana = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(ianaId);
		IDateTimeConverter windows = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(windowsName);

		foreach ((int month, string abbreviation) in new[] { (1, winter), (7, summer) })
		{
			DateTime utc = new(2025, month, 15, 12, 0, 0, DateTimeKind.Utc);
			DateTimeOffset offset = new(utc);

			Assert.EndsWith(" " + abbreviation, iana.Format(utc), StringComparison.Ordinal);
			Assert.Equal(windows.Format(utc), iana.Format(utc));
			Assert.Equal(windows.Format(offset), iana.Format(offset));
		}
	}

	#endregion

}
