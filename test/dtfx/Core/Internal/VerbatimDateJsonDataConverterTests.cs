// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Unit tests for <see cref="VerbatimDateJsonDataConverter"/>: the argument array is read without date parsing, and everything else is the upstream converter.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VerbatimDateJsonDataConverterTests
{
	private const string DATE_TEXT = "2026-01-01T10:00:00+05:30";
	private readonly VerbatimDateJsonDataConverter _converter = new();

	/// <summary>
	/// Verifies that the generic read, which is how the upstream binder reads the arguments, keeps a date-shaped string as a string token.
	/// </summary>
	[Fact]
	public void Deserialize_TokenArray_KeepsDateShapedStringsVerbatim()
	{
		// Act
		JToken[] tokens = _converter.Deserialize<JToken[]>($"[\"{DATE_TEXT}\",{{\"closed_at\":\"{DATE_TEXT}\"}}]");

		// Assert
		Assert.Equal(JTokenType.String, tokens[0].Type);
		Assert.Equal(DATE_TEXT, tokens[0].Value<string>());
		Assert.Equal(DATE_TEXT, tokens[1]["closed_at"]!.Value<string>());
	}

	/// <summary>
	/// Verifies that the upstream converter, in contrast, rewrites the same text, which is the reason for this converter.
	/// </summary>
	[Fact]
	public void Deserialize_TokenArrayWithTheUpstreamConverter_ParsesTheDate()
	{
		// Act
		JToken[] tokens = new TypelessJsonDataConverter().Deserialize<JToken[]>($"[\"{DATE_TEXT}\"]");

		// Assert
		Assert.Equal(JTokenType.Date, tokens[0].Type);
	}

	/// <summary>
	/// Verifies that every kind of element is read, in order, as a token with no parent.
	/// </summary>
	[Fact]
	public void Deserialize_TokenArray_ReadsEveryKindOfElement()
	{
		// Act
		JToken[] tokens = _converter.Deserialize<JToken[]>("[\"text\",1,2.5,true,null,{\"a\":[1,2]},[3,4]]");

		// Assert
		Assert.Equal(
			[JTokenType.String, JTokenType.Integer, JTokenType.Float, JTokenType.Boolean, JTokenType.Null, JTokenType.Object, JTokenType.Array],
			tokens.Select(x => x.Type));
		Assert.All(tokens, x => Assert.Null(x.Parent));
		Assert.True(JToken.DeepEquals(JToken.Parse("{\"a\":[1,2]}"), tokens[5]));
	}

	/// <summary>
	/// Verifies that an empty array is read as an empty array.
	/// </summary>
	[Fact]
	public void Deserialize_EmptyTokenArray_IsEmpty()
	{
		// Act
		JToken[] tokens = _converter.Deserialize<JToken[]>("[]");

		// Assert
		Assert.Empty(tokens);
	}

	/// <summary>
	/// Verifies that JSON that is not an array goes to the upstream converter, so its behaviour (here, a null) is unchanged.
	/// </summary>
	[Fact]
	public void Deserialize_TokenArrayFromNull_IsTheUpstreamResult()
	{
		// Act
		JToken[]? tokens = _converter.Deserialize<JToken[]>("null");

		// Assert
		Assert.Equal(new TypelessJsonDataConverter().Deserialize<JToken[]>("null"), tokens);
	}

	/// <summary>
	/// Verifies that any other target type is read by the upstream rules, dates included.
	/// </summary>
	[Fact]
	public void Deserialize_OtherType_UsesTheUpstreamRules()
	{
		// Arrange
		string json = $"{{\"when\":\"{DATE_TEXT}\",\"text\":\"{DATE_TEXT}\"}}";

		// Act
		DatedPayload? actual = _converter.Deserialize<DatedPayload>(json);
		DatedPayload? expected = new TypelessJsonDataConverter().Deserialize<DatedPayload>(json);

		// Assert
		Assert.NotNull(actual);
		Assert.Equal(expected, actual);
		Assert.Equal(DateTimeKind.Utc, actual.When.Kind);
	}

	/// <summary>
	/// Verifies that writing is the upstream behaviour.
	/// </summary>
	[Fact]
	public void Serialize_AnyPayload_ReturnsTheUpstreamResult()
	{
		// Arrange
		DatedPayload payload = new() { When = new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), Text = "text" };

		// Act
		string actual = _converter.Serialize(payload);

		// Assert
		Assert.Equal(new TypelessJsonDataConverter().Serialize(payload), actual);
	}

	/// <summary>
	/// Verifies that the array reader rejects JSON that is not an array.
	/// </summary>
	/// <param name="json">The JSON text.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("\"text\"")]
	[InlineData("")]
	public void ReadArray_NotAnArray_ThrowsInvalidOperation(string json)
	{
		// Act
		Exception exception = Assert.Throws<InvalidOperationException>(() => VerbatimDateJsonDataConverter.ReadArray(json));

		// Assert
		Assert.Contains("not a JSON array", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the array reader reports malformed JSON as a reader error.
	/// </summary>
	[Fact]
	public void ReadArray_MalformedJson_ThrowsJsonReaderException()
	{
		// Act and assert
		Assert.ThrowsAny<Newtonsoft.Json.JsonException>(() => VerbatimDateJsonDataConverter.ReadArray("[\"a\","));
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> text is rejected.
	/// </summary>
	[Fact]
	public void ReadArray_Null_ThrowsArgumentNull()
	{
		// Act and assert
		Assert.Throws<ArgumentNullException>(() => VerbatimDateJsonDataConverter.ReadArray(null!));
	}
}
