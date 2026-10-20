// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Http.Internal;

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Tests of how <see cref="JsonHttpActivities"/> fails and what it does with a response that has no content: a request body that is not JSON, an empty success body, and the failure an error status raises.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivitiesFailureTests : IDisposable
{
	private readonly TestMeterFactory _meterFactory = new();

	/// <inheritdoc/>
	public void Dispose() => _meterFactory.Dispose();

	/// <summary>
	/// Verifies that a body that is not JSON fails the activity as a task failure that is counted, without calling the client, and that the active counter goes back down.
	/// </summary>
	/// <param name="verb">The verb under test.</param>
	/// <param name="instrumentVerb">The verb as the instrument names spell it.</param>
	[Theory]
	[InlineData("GET", "get")]
	[InlineData("POST", "post")]
	[InlineData("PUT", "put")]
	[InlineData("PATCH", "patch")]
	[InlineData("DELETE", "delete")]
	public async Task Verb_WithABodyThatIsNotJson_FailsAsATaskFailureAndBalancesTheActiveCounter(string verb, string instrumentVerb)
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);
		FakeJsonHttpClient client = new();
		JsonHttpActivities activities = new(client, JmesPathEngine.Default, logger: null, _meterFactory);
		JsonHttpRequestV1 request = new("orders", Body: new JValue("this is not json"));

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => ActivityInvoker.InvokeAsync(activities, verb, request));

		// Assert
		Assert.NotNull(thrown.InnerException);
		Assert.Empty(client.Calls);
		Assert.Equal([1L], collector.ValuesOf($"activity.json_http_{instrumentVerb}.failures"));
		Assert.Equal([1L, -1L], collector.ValuesOf($"activity.json_http_{instrumentVerb}.active"));
	}

	/// <summary>
	/// Verifies that a successful response without content gives a null content instead of failing the activity.
	/// </summary>
	/// <param name="status">The status code of the response.</param>
	/// <param name="pathExpression">The path expression of the request, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(HttpStatusCode.NoContent, null)]
	[InlineData(HttpStatusCode.OK, null)]
	[InlineData(HttpStatusCode.NoContent, "id")]
	[InlineData(HttpStatusCode.OK, "id")]
	public async Task GetV1Async_OnASuccessWithoutContent_ReturnsNullContent(HttpStatusCode status, string? pathExpression)
	{
		// Arrange
		FakeJsonHttpClient client = new() { Respond = _ => new HttpResponseMessage(status) { Content = new StringContent(string.Empty) } };
		JsonHttpActivities activities = new(client, JmesPathEngine.Default, logger: null, _meterFactory);

		// Act
		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("orders", pathExpression));

		// Assert
		Assert.Equal(status, response.StatusCode);
		Assert.Null(response.Content);
	}

	/// <summary>
	/// Verifies that the failure an error status raises is thrown as it is, not wrapped a second time, counts one failure, and names the status code.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnAnErrorStatusWithOnErrorRaiseException_ThrowsOneUnwrappedFailureAndCountsItOnce()
	{
		// Arrange
		using MeasurementCollector collector = new(_meterFactory);
		FakeJsonHttpClient client = new() { Respond = static _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.ServiceUnavailable, "overloaded") };
		JsonHttpActivities activities = new(client, JmesPathEngine.Default, logger: null, _meterFactory);
		JsonHttpRequestV1 request = new("orders") { Options = JsonHttpRequestOptions.OnErrorRaiseException };

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(request));

		// Assert
		Assert.Contains("503", thrown.Message, StringComparison.Ordinal);
		Assert.Contains("overloaded", thrown.Message, StringComparison.Ordinal);
		Assert.Null(thrown.InnerException);
		Assert.Equal([1L], collector.ValuesOf("activity.json_http_get.failures"));
		Assert.Equal([1L, -1L], collector.ValuesOf("activity.json_http_get.active"));
	}

	/// <summary>
	/// Verifies that a long error body is cut to a bounded length and marked as truncated, so it does not fill the orchestration history.
	/// </summary>
	[Fact]
	public async Task GetV1Async_OnAnErrorStatusWithALongBody_CapsTheBodyInTheMessage()
	{
		// Arrange
		string body = new('x', 5000);
		FakeJsonHttpClient client = new() { Respond = _ => FakeJsonHttpClient.JsonResponse(HttpStatusCode.InternalServerError, body) };
		JsonHttpActivities activities = new(client, JmesPathEngine.Default, logger: null, _meterFactory);
		JsonHttpRequestV1 request = new("orders") { Options = JsonHttpRequestOptions.OnErrorRaiseException };

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(request));

		// Assert
		Assert.EndsWith("...(truncated)", thrown.Message, StringComparison.Ordinal);
		Assert.True(thrown.Message.Length < 1200, $"The message has {thrown.Message.Length} characters.");
		Assert.DoesNotContain(body, thrown.Message, StringComparison.Ordinal);
	}
}
