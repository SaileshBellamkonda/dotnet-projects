// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Data.Internal;

using Newtonsoft.Json.Linq;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Unit tests of <see cref="DatabaseParameterConverter"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseParameterConverterTests
{
	/// <summary>
	/// Verifies that a date-shaped string becomes a UTC <see cref="DateTime"/> of the same instant, however its offset is written.
	/// </summary>
	/// <param name="text">The date text.</param>
	/// <param name="expected">The expected instant, as ISO text in UTC.</param>
	[Theory]
	[InlineData("2026-01-01T10:00:00+05:30", "2026-01-01T04:30:00Z")]
	[InlineData("2026-01-01T10:00:00-02:00", "2026-01-01T12:00:00Z")]
	[InlineData("2026-01-01T10:00:00Z", "2026-01-01T10:00:00Z")]
	[InlineData("2026-01-01T10:00:00.1234567Z", "2026-01-01T10:00:00.1234567Z")]
	public void Convert_WithADateShapedString_ReturnsTheUtcDateTime(string text, string expected)
	{
		// Act
		object? result = DatabaseParameterConverter.Convert(text, parseDates: true);

		// Assert
		DateTime value = Assert.IsType<DateTime>(result);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal), value);
	}

	/// <summary>
	/// Verifies that a date without an offset is taken to be UTC and not local time.
	/// </summary>
	[Fact]
	public void Convert_WithADateWithoutAnOffset_ReturnsAUtcDateTimeWithTheSameClock()
	{
		// Act
		object? result = DatabaseParameterConverter.Convert("2026-01-01T10:00:00", parseDates: true);

		// Assert
		DateTime value = Assert.IsType<DateTime>(result);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc), value);
	}

	/// <summary>
	/// Verifies that the Microsoft date form is recognised, as it was by the framework's data converter.
	/// </summary>
	[Fact]
	public void Convert_WithAMicrosoftDate_ReturnsTheUtcDateTime()
	{
		// Act
		object? result = DatabaseParameterConverter.Convert("/Date(1767225600000)/", parseDates: true);

		// Assert
		DateTime value = Assert.IsType<DateTime>(result);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), value);
	}

	/// <summary>
	/// Verifies that strings that are not recognised as dates are returned as they are.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("Active")]
	[InlineData("INC0010001")]
	[InlineData("2026-01-01")]
	[InlineData("10:00:00")]
	[InlineData("not a date, only a rather long sentence of text")]
	[InlineData("2026-13-45T99:99:99Z")]
	public void Convert_WithATextThatIsNotADate_ReturnsTheSameString(string text)
	{
		// Act
		object? result = DatabaseParameterConverter.Convert(text, parseDates: true);

		// Assert
		Assert.Equal(text, Assert.IsType<string>(result));
	}

	/// <summary>
	/// Verifies that the conversion can be switched off, which leaves a date-shaped string as it is.
	/// </summary>
	[Fact]
	public void Convert_WithDateParsingOff_ReturnsTheSameString()
	{
		// Act
		object? result = DatabaseParameterConverter.Convert("2026-01-01T10:00:00+05:30", parseDates: false);

		// Assert
		Assert.Equal("2026-01-01T10:00:00+05:30", Assert.IsType<string>(result));
	}

	/// <summary>
	/// Verifies that <see langword="null"/>, numbers, booleans and objects are returned unchanged.
	/// </summary>
	[Fact]
	public void Convert_WithOtherValues_ReturnsThemUnchanged()
	{
		// Arrange
		JObject document = new() { ["a"] = "2026-01-01T10:00:00Z" };

		// Act and Assert
		Assert.Null(DatabaseParameterConverter.Convert(null, parseDates: true));
		Assert.Equal(42L, DatabaseParameterConverter.Convert(42L, parseDates: true));
		Assert.Equal(3.5, DatabaseParameterConverter.Convert(3.5, parseDates: true));
		Assert.Equal(true, DatabaseParameterConverter.Convert(true, parseDates: true));
		Assert.Same(document, DatabaseParameterConverter.Convert(document, parseDates: true));
	}

	/// <summary>
	/// Verifies that an array of date-shaped strings becomes a list of UTC <see cref="DateTime"/> values.
	/// </summary>
	[Fact]
	public void Convert_WithAnArrayOfDateShapedStrings_ReturnsAListOfUtcDateTimes()
	{
		// Arrange
		JArray array = ["2026-01-01T10:00:00+05:30", "2026-02-03T00:00:00Z"];

		// Act
		object? result = DatabaseParameterConverter.Convert(array, parseDates: true);

		// Assert
		List<DateTime> list = Assert.IsType<List<DateTime>>(result);
		Assert.Equal([new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), new DateTime(2026, 2, 3, 0, 0, 0, DateTimeKind.Utc)], list);
		Assert.All(list, static date => Assert.Equal(DateTimeKind.Utc, date.Kind));
	}

	/// <summary>
	/// Verifies that converting an array does not change the array that was passed in.
	/// </summary>
	[Fact]
	public void Convert_WithAnArrayOfDateShapedStrings_DoesNotChangeTheInput()
	{
		// Arrange
		JArray array = ["2026-01-01T10:00:00Z"];

		// Act
		_ = DatabaseParameterConverter.Convert(array, parseDates: true);

		// Assert
		JToken only = Assert.Single(array);
		Assert.Equal(JTokenType.String, only.Type);
		Assert.Equal("2026-01-01T10:00:00Z", only.Value<string>());
	}

	/// <summary>
	/// Verifies that an array of date-shaped strings stays a list of strings when date parsing is off.
	/// </summary>
	[Fact]
	public void Convert_WithAnArrayOfDateShapedStringsAndDateParsingOff_ReturnsAListOfStrings()
	{
		// Arrange
		JArray array = ["2026-01-01T10:00:00+05:30", "2026-02-03T00:00:00Z"];

		// Act
		object? result = DatabaseParameterConverter.Convert(array, parseDates: false);

		// Assert
		Assert.Equal(["2026-01-01T10:00:00+05:30", "2026-02-03T00:00:00Z"], Assert.IsType<List<string>>(result));
	}

	/// <summary>
	/// Verifies that an array that mixes date-shaped and other text keeps all of it as text, in either order.
	/// </summary>
	/// <param name="first">The first element.</param>
	/// <param name="second">The second element.</param>
	[Theory]
	[InlineData("abc", "2026-01-01T10:00:00Z")]
	[InlineData("2026-01-01T10:00:00Z", "abc")]
	public void Convert_WithAnArrayThatMixesDatesAndText_KeepsEveryElementAsText(string first, string second)
	{
		// Arrange
		JArray array = [first, second];

		// Act
		object? result = DatabaseParameterConverter.Convert(array, parseDates: true);

		// Assert
		Assert.Equal([first, second], Assert.IsType<List<string>>(result));
	}

	/// <summary>
	/// Verifies that an empty array becomes an empty string array and an array of numbers a list of numbers, as before.
	/// </summary>
	[Fact]
	public void Convert_WithAnEmptyArrayAndAnArrayOfNumbers_KeepsTheExistingBehaviour()
	{
		// Act
		object? empty = DatabaseParameterConverter.Convert(new JArray(), parseDates: true);
		object? numbers = DatabaseParameterConverter.Convert(new JArray(1L, 2L, 3L), parseDates: true);

		// Assert
		Assert.Empty(Assert.IsType<string[]>(empty));
		Assert.Equal([1L, 2L, 3L], Assert.IsType<List<long>>(numbers));
	}

	/// <summary>
	/// Verifies that an array with a JSON null or with elements of different types becomes a list of objects that holds every element as it is, instead of failing.
	/// </summary>
	/// <param name="json">The array as JSON.</param>
	/// <param name="expected">The expected elements.</param>
	[Theory]
	[MemberData(nameof(MixedArrays))]
	public void Convert_WithAnArrayThatHoldsNullsOrMixedTypes_ReturnsAListOfObjects(string json, object?[] expected)
	{
		// Arrange
		JArray array = JArray.Parse(json);

		// Act
		object? result = DatabaseParameterConverter.Convert(array, parseDates: true);

		// Assert
		Assert.Equal(expected, Assert.IsType<List<object>>(result));
	}

	/// <summary>
	/// Verifies that an array of text with a JSON null keeps being a list of strings, as before.
	/// </summary>
	[Fact]
	public void Convert_WithAnArrayOfTextAndANull_KeepsAListOfStrings()
	{
		// Act
		object? result = DatabaseParameterConverter.Convert(JArray.Parse("""["a", null]"""), parseDates: true);

		// Assert
		Assert.Equal<string?>(["a", null], Assert.IsType<List<string>>(result));
	}

	/// <summary>Gets the arrays that cannot be a list of one element type, with the elements the list must hold.</summary>
	public static TheoryData<string, object?[]> MixedArrays => new()
	{
		{ "[null, 1]", [null, 1L] },
		{ "[null, null]", [null, null] },
		{ """[1, "a"]""", [1L, "a"] },
		{ """["a", 1, true]""", ["a", 1L, true] },
	};

	/// <summary>
	/// Verifies that the options enable the conversion by default.
	/// </summary>
	[Fact]
	public void DatabaseOptions_ParseDateParameters_IsOnByDefault()
	{
		// Act and Assert
		Assert.True(new DatabaseOptions().ParseDateParameters);
	}
}
