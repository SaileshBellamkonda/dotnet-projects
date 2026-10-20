// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Http.Internal;
using Newtonsoft.Json;

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Behaviour tests of <see cref="JsonHttpActivities"/> over a hand-written <see cref="IJsonHttpClient"/>: how a request reaches the client and how the client's response becomes a <see cref="JsonHttpResponseV1"/>.
/// </summary>
/// <remarks>
/// These pin the behaviour as it is shipped, so a change to it is a deliberate decision and not a side effect.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivitiesTests : IDisposable
{
	private const string ERROR_BODY = "no such resource";

	private readonly TestMeterFactory _meterFactory = new();

	/// <inheritdoc/>
	public void Dispose() => _meterFactory.Dispose();

	private JsonHttpActivities CreateActivities(FakeJsonHttpClient client, ILogger<JsonHttpActivities>? logger = null)
		=> new(client, JmesPathEngine.Default, logger, _meterFactory);

	/// <summary>
	/// Verifies that each verb reaches the client method of the same verb, with the request path.
	/// </summary>
	/// <param name="verb">The verb under test.</param>
	[Theory]
	[InlineData("GET")]
	[InlineData("POST")]
	[InlineData("PUT")]
	[InlineData("PATCH")]
	[InlineData("DELETE")]
	public async Task Verb_WithARequest_CallsTheMatchingClientMethodOnce(string verb)
	{
		// Arrange
		FakeJsonHttpClient client = new();
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		JsonHttpResponseV1 response = await ActivityInvoker.InvokeAsync(activities, verb, new JsonHttpRequestV1("orders/42"));

		// Assert
		FakeJsonHttpClient.RecordedCall call = Assert.Single(client.Calls);
		Assert.Equal(verb, call.Verb);
		Assert.Equal("orders/42", call.Path);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	/// <summary>
	/// Verifies that the body, query and headers of the request reach the client, and that the JSON body arrives as an equivalent JSON node.
	/// </summary>
	[Fact]
	public async Task PostV1Async_WithBodyQueryAndHeaders_PassesThemToTheClient()
	{
		// Arrange
		FakeJsonHttpClient client = new();
		JsonHttpActivities activities = CreateActivities(client);
		Dictionary<string, string> query = new() { ["expand"] = "lines" };
		Dictionary<string, string> headers = new() { ["X-Request-Source"] = "nightly-sync" };
		JsonHttpRequestV1 request = new("orders", Body: JObject.Parse("""{"name":"widget","tags":["a","b"],"nested":{"count":3}}"""), Query: query, Headers: headers);

		// Act
		await activities.PostV1Async(request);

		// Assert
		FakeJsonHttpClient.RecordedCall call = Assert.Single(client.Calls);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"name":"widget","tags":["a","b"],"nested":{"count":3}}"""), call.Body));
		Assert.Same(query, call.Query);
		Assert.Same(headers, call.Headers);
	}

	/// <summary>
	/// Verifies that a request without a body, query or headers passes none of them on.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WithOnlyAPath_PassesNoBodyQueryOrHeaders()
	{
		// Arrange
		FakeJsonHttpClient client = new();
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		await activities.GetV1Async(new JsonHttpRequestV1("orders"));

		// Assert
		FakeJsonHttpClient.RecordedCall call = Assert.Single(client.Calls);
		Assert.Null(call.Body);
		Assert.Null(call.Query);
		Assert.Null(call.Headers);
	}

	/// <summary>
	/// Verifies that a successful response has its JSON content parsed and its headers copied.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnSuccess_ParsesTheContentAndCopiesTheResponseHeaders()
	{
		// Arrange
		FakeJsonHttpClient client = new()
		{
			Respond = static _ =>
			{
				HttpResponseMessage response = FakeJsonHttpClient.JsonResponse(HttpStatusCode.OK, """{"id":42,"name":"widget"}""");
				response.Headers.Add("X-Trace", "abc");
				return response;
			},
		};
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("orders/42"));

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(JToken.DeepEquals(JToken.Parse("""{"id":42,"name":"widget"}"""), response.Content));
		Assert.NotNull(response.Headers);
		Assert.Equal(["abc"], response.Headers["X-Trace"]);
		Assert.Null(response.RawContent);
		Assert.True(response.IsSuccessCode());
	}

	/// <summary>
	/// Verifies that a JMESPath expression is applied to the content before it is parsed.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WithAPathExpression_ReturnsOnlyTheExtractedValue()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.OK, """{"items":[{"name":"first"},{"name":"second"}]}""") };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("items", PathExpression: "items[1].name"));

		// Assert
		JToken content = Assert.IsAssignableFrom<JToken>(response.Content);
		Assert.Equal(JTokenType.String, content.Type);
		Assert.Equal("second", content.Value<string>());
	}

	/// <summary>
	/// Verifies that SkipContent leaves the content out of a successful response.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WithSkipContent_LeavesTheContentOut()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.OK, """{"id":42}""") };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("orders/42") { Options = JsonHttpRequestOptions.SkipContent });

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(response.Content);
		Assert.Null(response.RawContent);
	}

	/// <summary>
	/// Verifies that content which is not JSON fails the activity, with the parser's exception kept as the inner exception.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WithContentThatIsNotJson_ThrowsATaskFailureWrappingTheParserError()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.OK, "this is not json") };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(new JsonHttpRequestV1("orders")));

		// Assert
		Assert.IsType<JsonReaderException>(thrown.InnerException);
	}

	/// <summary>
	/// Verifies that an error status without any error option comes back as a status only, without throwing.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnAnErrorStatusWithoutOptions_ReturnsTheStatusOnly()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.NotFound, ERROR_BODY) };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("orders/7"));

		// Assert
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.False(response.IsSuccessCode());
		Assert.Null(response.Content);
		Assert.Null(response.RawContent);
	}

	/// <summary>
	/// Verifies that OnErrorReturnContent returns the body of an error response as raw content.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnAnErrorStatusWithOnErrorReturnContent_ReturnsTheRawBody()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.NotFound, ERROR_BODY) };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("orders/7") { Options = JsonHttpRequestOptions.OnErrorReturnContent });

		// Assert
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Equal(ERROR_BODY, response.RawContent);
		Assert.Null(response.Content);
	}

	/// <summary>
	/// Verifies that OnErrorRaiseException fails the activity with a message that carries the status code and the error body.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnAnErrorStatusWithOnErrorRaiseException_ThrowsATaskFailureWithTheStatusAndTheBody()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.InternalServerError, ERROR_BODY) };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(new JsonHttpRequestV1("orders/7") { Options = JsonHttpRequestOptions.OnErrorRaiseException }));

		// Assert
		Assert.Contains("500", thrown.Message, StringComparison.Ordinal);
		Assert.EndsWith(ERROR_BODY, thrown.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that raising wins over returning the body when both error options are set.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnAnErrorStatusWithBothErrorOptions_Throws()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.BadGateway, ERROR_BODY) };
		JsonHttpActivities activities = CreateActivities(client);
		JsonHttpRequestV1 request = new("orders/7") { Options = JsonHttpRequestOptions.OnErrorReturnContent | JsonHttpRequestOptions.OnErrorRaiseException };

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(request));

		// Assert
		Assert.Contains("502", thrown.Message, StringComparison.Ordinal);
		Assert.EndsWith(ERROR_BODY, thrown.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an error option does not turn a successful response into an error.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnSuccessWithErrorOptions_ReturnsTheContentAsUsual()
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.Created, """{"id":1}""") };
		JsonHttpActivities activities = CreateActivities(client);
		JsonHttpRequestV1 request = new("orders") { Options = JsonHttpRequestOptions.OnErrorReturnContent | JsonHttpRequestOptions.OnErrorRaiseException };

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(request);

		// Assert
		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.True(JToken.DeepEquals(JToken.Parse("""{"id":1}"""), response.Content));
		Assert.Null(response.RawContent);
	}

	/// <summary>
	/// Verifies that a failure of the client call fails the activity and keeps the original exception as the inner exception.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WhenTheClientThrows_ThrowsATaskFailureWrappingTheOriginalException()
	{
		// Arrange
		HttpRequestException failure = new("connection refused");
		FakeJsonHttpClient client = new() { Respond = _ => throw failure };
		JsonHttpActivities activities = CreateActivities(client);

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(new JsonHttpRequestV1("orders")));

		// Assert
		Assert.Equal("connection refused", thrown.Message);
		Assert.Same(failure, thrown.InnerException);
	}

	/// <summary>
	/// Verifies that a failure is logged once, at error level, with the original exception.
	/// </summary>
	[Fact]
	public async Task GetV1Async_WhenTheClientThrows_LogsOneErrorWithTheOriginalException()
	{
		// Arrange
		HttpRequestException failure = new("connection refused");
		FakeJsonHttpClient client = new() { Respond = _ => throw failure };
		CapturingLogger<JsonHttpActivities> logger = new();
		JsonHttpActivities activities = CreateActivities(client, logger);

		// Act
		await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(new JsonHttpRequestV1("orders")));

		// Assert
		CapturingLogger<JsonHttpActivities>.LogEntry entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Error, entry.Level);
		Assert.Equal("Exception : connection refused", entry.Message);
		Assert.Same(failure, entry.Exception);
	}

	/// <summary>
	/// Verifies that a success logs nothing.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnSuccess_LogsNothing()
	{
		// Arrange
		FakeJsonHttpClient client = new();
		CapturingLogger<JsonHttpActivities> logger = new();
		JsonHttpActivities activities = CreateActivities(client, logger);

		// Act
		await activities.GetV1Async(new JsonHttpRequestV1("orders"));

		// Assert
		Assert.Empty(logger.Entries);
	}

	/// <summary>
	/// Verifies the boundaries of the success range: 200 to 299 inclusive.
	/// </summary>
	/// <param name="statusCode">The status code.</param>
	/// <param name="expected">Whether it counts as success.</param>
	[Theory]
	[InlineData(100, false)]
	[InlineData(199, false)]
	[InlineData(200, true)]
	[InlineData(204, true)]
	[InlineData(299, true)]
	[InlineData(300, false)]
	[InlineData(404, false)]
	[InlineData(500, false)]
	public void IsSuccessCode_AtTheBoundaries_FollowsTheTwoHundredRange(int statusCode, bool expected)
	{
		// Arrange
		JsonHttpResponseV1 response = new((HttpStatusCode)statusCode);

		// Act
		bool actual = response.IsSuccessCode();

		// Assert
		Assert.Equal(expected, actual);
	}
}
