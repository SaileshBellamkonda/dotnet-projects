// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Wire-format tests of the activity DTOs: each one is serialized with the converter that writes the orchestration history and compared with a committed golden file, so renaming or retyping a property fails a test
/// instead of corrupting the replay of a running orchestration.
/// </summary>
/// <remarks>
/// A changed golden file is a wire-format change and needs a new DTO version (<c>V2</c>), not an edit of the existing one.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpWireFormatTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static JsonHttpRequestV1 CreateRequest()
	{
		JsonHttpRequestV1 request = new(
			"orders/42/lines",
			PathExpression: "items[0].id",
			Body: JObject.Parse("""{"name":"widget","tags":["a","b"],"nested":{"count":3,"ratio":1.5,"active":true,"note":null}}"""),
			Query: new Dictionary<string, string> { ["expand"] = "lines" },
			Headers: new Dictionary<string, string> { ["X-Request-Source"] = "nightly-sync" })
		{
			Options = JsonHttpRequestOptions.SkipContent | JsonHttpRequestOptions.OnErrorReturnContent,
		};
		request.AdditionalData["tenant"] = "contoso";
		return request;
	}

	private static JsonHttpResponseV1 CreateResponse()
	{
		JsonHttpResponseV1 response = new(
			HttpStatusCode.Created,
			Content: JObject.Parse("""{"id":42,"lines":[{"sku":"A-1","quantity":2}]}"""),
			Headers: new Dictionary<string, IEnumerable<string>> { ["ETag"] = ["\"v7\""], ["X-Trace"] = ["abc", "def"] },
			RawContent: "{\"id\":42}");
		response.AdditionalData["batch"] = "b-7";
		return response;
	}

	/// <summary>
	/// Verifies the stored JSON of a fully populated request.
	/// </summary>
	[Fact]
	public void JsonHttpRequestV1_Serialized_MatchesTheGoldenFile()
	{
		// Arrange
		JsonHttpRequestV1 request = CreateRequest();

		// Act and Assert
		WireGolden.AssertMatches(request, nameof(JsonHttpRequestV1));
	}

	/// <summary>
	/// Verifies that a request stored by an earlier release is read back into the same values.
	/// </summary>
	[Fact]
	public void JsonHttpRequestV1_ReadFromTheGoldenFile_RestoresEveryValue()
	{
		// Act
		JsonHttpRequestV1 request = WireGolden.ReadGolden<JsonHttpRequestV1>(nameof(JsonHttpRequestV1));

		// Assert
		Assert.Equal("orders/42/lines", request.Path);
		Assert.Equal("items[0].id", request.PathExpression);
		Assert.True(JToken.DeepEquals(JObject.Parse("""{"name":"widget","tags":["a","b"],"nested":{"count":3,"ratio":1.5,"active":true,"note":null}}"""), request.Body));
		Assert.Equal(new Dictionary<string, string> { ["expand"] = "lines" }, request.Query);
		Assert.Equal(new Dictionary<string, string> { ["X-Request-Source"] = "nightly-sync" }, request.Headers);
		Assert.Equal(JsonHttpRequestOptions.SkipContent | JsonHttpRequestOptions.OnErrorReturnContent, request.Options);
		Assert.Equal("contoso", request.AdditionalData["tenant"]);
	}

	/// <summary>
	/// Verifies that a request stored with only its path, as an older release may have written it, still reads back with the other members at their defaults.
	/// </summary>
	[Fact]
	public void JsonHttpRequestV1_ReadFromAPathOnlyEntry_DefaultsTheOtherMembers()
	{
		// Act
		JsonHttpRequestV1 request = _converter.Deserialize<JsonHttpRequestV1>("""{"path":"orders"}""");

		// Assert
		Assert.Equal("orders", request.Path);
		Assert.Null(request.PathExpression);
		Assert.Null(request.Body);
		Assert.Null(request.Query);
		Assert.Null(request.Headers);
		Assert.Equal(JsonHttpRequestOptions.None, request.Options);
		Assert.Empty(request.AdditionalData);
	}

	/// <summary>
	/// Verifies the stored JSON of a fully populated response.
	/// </summary>
	[Fact]
	public void JsonHttpResponseV1_Serialized_MatchesTheGoldenFile()
	{
		// Arrange
		JsonHttpResponseV1 response = CreateResponse();

		// Act and Assert
		WireGolden.AssertMatches(response, nameof(JsonHttpResponseV1));
	}

	/// <summary>
	/// Verifies that a response stored by an earlier release is read back into the same values.
	/// </summary>
	[Fact]
	public void JsonHttpResponseV1_ReadFromTheGoldenFile_RestoresEveryValue()
	{
		// Act
		JsonHttpResponseV1 response = WireGolden.ReadGolden<JsonHttpResponseV1>(nameof(JsonHttpResponseV1));

		// Assert
		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.True(JToken.DeepEquals(JObject.Parse("""{"id":42,"lines":[{"sku":"A-1","quantity":2}]}"""), response.Content));
		Assert.NotNull(response.Headers);
		Assert.Equal(["\"v7\""], response.Headers["ETag"]);
		Assert.Equal(["abc", "def"], response.Headers["X-Trace"]);
		Assert.Equal("{\"id\":42}", response.RawContent);
		Assert.Equal("b-7", response.AdditionalData["batch"]);
		Assert.True(response.IsSuccessCode());
	}

	/// <summary>
	/// Verifies that a response stored with only its status code, as an older release may have written it, still reads back with the other members at their defaults.
	/// </summary>
	[Fact]
	public void JsonHttpResponseV1_ReadFromAStatusOnlyEntry_DefaultsTheOtherMembers()
	{
		// Act
		JsonHttpResponseV1 response = _converter.Deserialize<JsonHttpResponseV1>("""{"statusCode":"NoContent"}""");

		// Assert
		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Null(response.Content);
		Assert.Null(response.Headers);
		Assert.Null(response.RawContent);
		Assert.Empty(response.AdditionalData);
	}

	/// <summary>
	/// Verifies the stored JSON of the request options enumeration, combined from several flags.
	/// </summary>
	[Fact]
	public void JsonHttpRequestOptions_Serialized_MatchesTheGoldenFile()
	{
		// Arrange
		JsonHttpRequestOptions options = JsonHttpRequestOptions.SkipContent | JsonHttpRequestOptions.OnErrorReturnContent | JsonHttpRequestOptions.OnErrorRaiseException;

		// Act and Assert
		WireGolden.AssertMatches(options, nameof(JsonHttpRequestOptions));
	}

	/// <summary>
	/// Verifies that the stored options value is read back as the same set of flags.
	/// </summary>
	[Fact]
	public void JsonHttpRequestOptions_ReadFromTheGoldenFile_RestoresTheFlags()
	{
		// Act
		JsonHttpRequestOptions options = WireGolden.ReadGolden<JsonHttpRequestOptions>(nameof(JsonHttpRequestOptions));

		// Assert
		Assert.Equal(JsonHttpRequestOptions.SkipContent | JsonHttpRequestOptions.OnErrorReturnContent | JsonHttpRequestOptions.OnErrorRaiseException, options);
	}

	/// <summary>
	/// Verifies the numeric value of each flag. The history stores the flag names, but the activity tests the flags bitwise and code may persist the raw number, so the numbers are part of the contract too.
	/// </summary>
	/// <param name="option">The flag.</param>
	/// <param name="value">Its stored number.</param>
	[Theory]
	[InlineData(JsonHttpRequestOptions.None, 0)]
	[InlineData(JsonHttpRequestOptions.SkipContent, 2)]
	[InlineData(JsonHttpRequestOptions.OnErrorReturnContent, 4)]
	[InlineData(JsonHttpRequestOptions.OnErrorRaiseException, 8)]
	public void JsonHttpRequestOptions_EachFlag_HasItsStoredNumber(JsonHttpRequestOptions option, int value)
	{
		// Act
		int actual = (int)option;

		// Assert
		Assert.Equal(value, actual);
	}

	/// <summary>
	/// Verifies the numeric value of each response format. The type is not part of any DTO of this family, so only the public numbers are pinned.
	/// </summary>
	/// <param name="type">The response format.</param>
	/// <param name="value">Its number.</param>
	[Theory]
	[InlineData(HttpResultType.Raw, 0)]
	[InlineData(HttpResultType.Json, 1)]
	[InlineData(HttpResultType.Xml, 2)]
	[InlineData(HttpResultType.None, 99)]
	public void HttpResultType_EachValue_HasItsNumber(HttpResultType type, int value)
	{
		// Act
		int actual = (int)type;

		// Assert
		Assert.Equal(value, actual);
	}
}
