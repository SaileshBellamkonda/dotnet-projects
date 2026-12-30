// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

public partial class DefaultDateTimeConverterTests
{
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
		// Windows registers the Windows zone names only, so there the IANA id finds nothing.
		IDateTimeConverter? iana = OperatingSystem.IsWindows()
			? null
			: _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(ianaId);
		if (OperatingSystem.IsWindows())
		{
			Assert.Null(_serviceProvider.GetKeyedService<IDateTimeConverter>(ianaId));
		}

		IDateTimeConverter windows = _serviceProvider.GetRequiredKeyedService<IDateTimeConverter>(windowsName);

		foreach ((int month, string abbreviation) in new[] { (1, winter), (7, summer) })
		{
			DateTime utc = new(2025, month, 15, 12, 0, 0, DateTimeKind.Utc);
			DateTimeOffset offset = new(utc);

			Assert.EndsWith(" " + abbreviation, windows.Format(utc), StringComparison.Ordinal);
			if (iana is not null)
			{
				Assert.Equal(windows.Format(utc), iana.Format(utc));
				Assert.Equal(windows.Format(offset), iana.Format(offset));
			}
		}
	}

	#endregion
}
