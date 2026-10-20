// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Tests of how date-shaped values in activity arguments are bound, per argument shape (the behaviour table of the activity runner).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InternalMethodTaskActivityDateTests
{
	private const string OFFSET_TEXT = "2026-01-01T10:00:00+05:30";
	private const string UTC_TEXT = "2026-01-01T04:30:00Z";
	private const string LOCAL_TEXT = "2026-01-01T10:00:00";
	private static readonly DateTime _offsetInstant = new(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc);

	private static async Task<object?> BindAsync(string method, params IEnumerable<string> rawArguments)
	{
		(SampleActivities fixture, _) = await ActivityRunner.RunAsync(method, ActivityRunner.Raw(rawArguments)).ConfigureAwait(false);
		return fixture.Received;
	}

	/// <summary>
	/// Verifies that a string argument whose whole value looks like a date keeps its exact text.
	/// </summary>
	[Fact]
	public async Task Bind_StringThatLooksLikeADate_IsVerbatim()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeString), $"\"{OFFSET_TEXT}\"");

		// Assert
		Assert.Equal(OFFSET_TEXT, received);
	}

	/// <summary>
	/// Verifies that strings that merely resemble dates (no time part, or no <c>T</c> separator) are never touched.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("2026-01-01")]
	[InlineData("2026-01-01 10:00:00")]
	[InlineData("Sent from my iPhone")]
	[InlineData("2026-01-01T10:00")]
	public async Task Bind_StringThatDoesNotLookLikeADate_IsUntouched(string text)
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeString), $"\"{text}\"");

		// Assert
		Assert.Equal(text, received);
	}

	/// <summary>
	/// Verifies that every element of a string array keeps its exact text, including one that looks like a date.
	/// </summary>
	[Fact]
	public async Task Bind_StringArrayWithADate_KeepsEveryElementVerbatim()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeStringArray), $"[\"{OFFSET_TEXT}\",\"plain\"]");

		// Assert
		Assert.Equal([OFFSET_TEXT, "plain"], Assert.IsType<string[]>(received));
	}

	/// <summary>
	/// Verifies that a string dictionary value keeps its exact text, including one that looks like a date.
	/// </summary>
	[Fact]
	public async Task Bind_StringDictionaryWithADate_KeepsEveryValueVerbatim()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeStringDictionary), $"{{\"closed_at\":\"{OFFSET_TEXT}\",\"note\":\"plain\"}}");

		// Assert
		Dictionary<string, string> fields = Assert.IsType<Dictionary<string, string>>(received);
		Assert.Equal(OFFSET_TEXT, fields["closed_at"]);
		Assert.Equal("plain", fields["note"]);
	}

	/// <summary>
	/// Verifies that an untyped argument that looks like a date stays the original string and is not turned into a <see cref="DateTime"/>.
	/// </summary>
	[Fact]
	public async Task Bind_ObjectThatLooksLikeADate_StaysAString()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeObject), $"\"{OFFSET_TEXT}\"");

		// Assert
		Assert.Equal(OFFSET_TEXT, Assert.IsType<string>(received));
	}

	/// <summary>
	/// Verifies that an untyped dictionary value that looks like a date stays the original string.
	/// </summary>
	[Fact]
	public async Task Bind_ObjectDictionaryWithADate_StaysAString()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeObjectDictionary), $"{{\"when\":\"{OFFSET_TEXT}\"}}");

		// Assert
		Assert.Equal(OFFSET_TEXT, Assert.IsType<string>(Assert.IsType<Dictionary<string, object>>(received)["when"]));
	}

	/// <summary>
	/// Verifies that a Newtonsoft token argument that looks like a date is a string token with the original text.
	/// </summary>
	[Fact]
	public async Task Bind_TokenThatLooksLikeADate_IsAVerbatimStringToken()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeToken), $"\"{OFFSET_TEXT}\"");

		// Assert
		JToken token = Assert.IsAssignableFrom<JToken>(received);
		Assert.Equal(JTokenType.String, token.Type);
		Assert.Equal(OFFSET_TEXT, token.Value<string>());
	}

	/// <summary>
	/// Verifies that a string literal inside a Newtonsoft object argument keeps its exact text even when it looks like a date (the rule literal of a comparison).
	/// </summary>
	[Fact]
	public async Task Bind_ObjectTokenWithADateLiteral_KeepsTheLiteralVerbatim()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeObjectToken), $"{{\"==\":[{{\"var\":\"a\"}},\"{OFFSET_TEXT}\"]}}");

		// Assert
		JObject rule = Assert.IsType<JObject>(received);
		JToken literal = rule["=="]![1]!;
		Assert.Equal(JTokenType.String, literal.Type);
		Assert.Equal(OFFSET_TEXT, literal.Value<string>());
	}

	/// <summary>
	/// Verifies that a top-level date argument arrives as a UTC <see cref="DateTime"/>.
	/// </summary>
	/// <param name="text">The date text.</param>
	[Theory]
	[InlineData(OFFSET_TEXT)]
	[InlineData(UTC_TEXT)]
	[InlineData(LOCAL_TEXT)]
	public async Task Bind_DateTimeArgument_IsUtc(string text)
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeDateTime), $"\"{text}\"");

		// Assert
		DateTime value = Assert.IsType<DateTime>(received);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
	}

	/// <summary>
	/// Verifies that a top-level date argument keeps the instant it was written with.
	/// </summary>
	/// <param name="text">The date text.</param>
	[Theory]
	[InlineData(OFFSET_TEXT)]
	[InlineData(UTC_TEXT)]
	public async Task Bind_DateTimeArgument_KeepsTheInstant(string text)
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeDateTime), $"\"{text}\"");

		// Assert
		Assert.Equal(_offsetInstant, Assert.IsType<DateTime>(received));
	}

	/// <summary>
	/// Verifies that an optional date argument arrives as a UTC <see cref="DateTime"/> when present and as <see langword="null"/> when null.
	/// </summary>
	[Fact]
	public async Task Bind_NullableDateTimeArgument_IsUtcOrNull()
	{
		// Act
		object? present = await BindAsync(nameof(SampleActivities.TakeNullableDateTime), $"\"{OFFSET_TEXT}\"");
		object? absent = await BindAsync(nameof(SampleActivities.TakeNullableDateTime), "null");

		// Assert
		DateTime value = Assert.IsType<DateTime>(present);
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(_offsetInstant, value);
		Assert.Null(absent);
	}

	/// <summary>
	/// Verifies that a <see cref="DateTimeOffset"/> argument keeps the offset it was written with.
	/// </summary>
	[Fact]
	public async Task Bind_DateTimeOffsetArgument_KeepsTheOffset()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeDateTimeOffset), $"\"{OFFSET_TEXT}\"");

		// Assert
		DateTimeOffset value = Assert.IsType<DateTimeOffset>(received);
		Assert.Equal(TimeSpan.FromMinutes(330), value.Offset);
		Assert.Equal(_offsetInstant, value.UtcDateTime);
	}

	/// <summary>
	/// Verifies that a <see cref="DateTimeOffset"/> argument written in UTC has a zero offset.
	/// </summary>
	[Fact]
	public async Task Bind_DateTimeOffsetArgumentInUtc_HasAZeroOffset()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeDateTimeOffset), $"\"{UTC_TEXT}\"");

		// Assert
		DateTimeOffset value = Assert.IsType<DateTimeOffset>(received);
		Assert.Equal(TimeSpan.Zero, value.Offset);
		Assert.Equal(_offsetInstant, value.UtcDateTime);
	}

	/// <summary>
	/// Verifies that the Microsoft JSON date format (<c>/Date(1234)/</c>) is no longer accepted for a <see cref="DateTime"/> parameter, because the text is not date-parsed on the way in. The repo's own writer emits ISO 8601.
	/// </summary>
	[Fact]
	public async Task Bind_MicrosoftJsonDateForDateTime_IsRejected()
	{
		// Act
		await Assert.ThrowsAsync<FormatException>(
			() => BindAsync(nameof(SampleActivities.TakeDateTime), "\"/Date(1234)/\""));
	}

	/// <summary>
	/// Verifies that a date member of a nested object written with a <c>Z</c> stays <see cref="DateTimeKind.Utc"/>, which is what the repo's own writer emits.
	/// </summary>
	[Fact]
	public async Task Bind_NestedDateTimeMemberInUtc_IsUtc()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakePayload), $"{{\"when\":\"{UTC_TEXT}\"}}");

		// Assert
		DateTime value = Assert.IsType<DatedPayload>(received).When;
		Assert.Equal(DateTimeKind.Utc, value.Kind);
		Assert.Equal(_offsetInstant, value);
	}

	/// <summary>
	/// Verifies that a date member of a nested object written with an offset is parsed by the upstream rules of the member: it is a <see cref="DateTimeKind.Local"/> time for the same instant, and is not normalized.
	/// </summary>
	[Fact]
	public async Task Bind_NestedDateTimeMemberWithAnOffset_IsLocalForTheSameInstant()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakePayload), $"{{\"when\":\"{OFFSET_TEXT}\"}}");

		// Assert
		DateTime value = Assert.IsType<DatedPayload>(received).When;
		Assert.Equal(DateTimeKind.Local, value.Kind);
		Assert.Equal(_offsetInstant, value.ToUniversalTime());
	}

	/// <summary>
	/// Verifies that a date member of a nested object written without an offset is <see cref="DateTimeKind.Unspecified"/> and is not normalized.
	/// </summary>
	[Fact]
	public async Task Bind_NestedDateTimeMemberWithoutAnOffset_IsUnspecified()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakePayload), $"{{\"when\":\"{LOCAL_TEXT}\"}}");

		// Assert
		DateTime value = Assert.IsType<DatedPayload>(received).When;
		Assert.Equal(DateTimeKind.Unspecified, value.Kind);
		Assert.Equal(new DateTime(2026, 1, 1, 10, 0, 0), value);
	}

	/// <summary>
	/// Verifies that string members of a nested object keep their exact text when the whole value looks like a date, and so do the values of its string dictionary.
	/// </summary>
	[Fact]
	public async Task Bind_NestedStringMembersThatLookLikeDates_AreVerbatim()
	{
		// Act
		object? received = await BindAsync(
			nameof(SampleActivities.TakePayload),
			$"{{\"text\":\"{OFFSET_TEXT}\",\"fields\":{{\"closed_at\":\"{OFFSET_TEXT}\"}}}}");

		// Assert
		DatedPayload payload = Assert.IsType<DatedPayload>(received);
		Assert.Equal(OFFSET_TEXT, payload.Text);
		Assert.Equal(OFFSET_TEXT, payload.Fields!["closed_at"]);
	}

	/// <summary>
	/// Verifies that a Newtonsoft object member of a nested object keeps its date-shaped literals as the original strings.
	/// </summary>
	[Fact]
	public async Task Bind_NestedObjectMemberWithADateLiteral_KeepsTheLiteralVerbatim()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakePayload), $"{{\"rule\":{{\"==\":[{{\"var\":\"a\"}},\"{OFFSET_TEXT}\"]}}}}");

		// Assert
		JObject rule = Assert.IsType<DatedPayload>(received).Rule!;
		Assert.Equal(JTokenType.String, rule["=="]![1]!.Type);
		Assert.Equal(OFFSET_TEXT, rule["=="]![1]!.Value<string>());
	}

	/// <summary>
	/// Verifies that the arguments of a generic activity are read verbatim as well.
	/// </summary>
	[Fact]
	public async Task Bind_GenericMethodArgument_IsVerbatim()
	{
		// Act
		(_, string result) = await ActivityRunner.RunAsync(
			nameof(SampleActivities.EchoWithTypeArgument),
			ActivityRunner.Raw("[\"System.Int32, System.Private.CoreLib\"]", $"[\"{OFFSET_TEXT}\"]"));

		// Assert
		Assert.Equal($"\"{OFFSET_TEXT}\"", result);
	}

	/// <summary>
	/// Verifies a known limitation that verbatim reading does not remove: a number with a trailing zero inside a Newtonsoft object is a float, so <c>1.10</c> is <c>1.1</c> once read.
	/// </summary>
	[Fact]
	public async Task Bind_DecimalLiteralInsideAToken_IsReadAsAFloat()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeObjectToken), "{\"n\":1.10}");

		// Assert
		JToken number = Assert.IsType<JObject>(received)["n"]!;
		Assert.Equal(JTokenType.Float, number.Type);
		Assert.Equal("1.1", number.ToString(Newtonsoft.Json.Formatting.None));
	}

	/// <summary>
	/// Verifies that the other number and text shapes in a Newtonsoft object argument pass through.
	/// </summary>
	[Fact]
	public async Task Bind_ObjectTokenWithPlainValues_KeepsThem()
	{
		// Act
		object? received = await BindAsync(nameof(SampleActivities.TakeObjectToken), "{\"a\":\"plain\",\"b\":[1,2],\"c\":true,\"d\":null}");

		// Assert
		Assert.True(JToken.DeepEquals(JObject.Parse("{\"a\":\"plain\",\"b\":[1,2],\"c\":true,\"d\":null}"), Assert.IsType<JObject>(received)));
	}
}
