// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Http.Internal;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Proves <see cref="JsonHttpSteps"/> treats a successful response without a body as having no content instead
/// of failing to parse an empty string as JSON.
/// </summary>
public sealed class JsonHttpStepsEmptyContentTests
{
	/// <summary>A 204 (or a 200 with no content) without <see cref="JsonHttpRequestOptions.SkipContent"/> yields a null <see cref="JsonHttpResponseV1.Content"/>.</summary>
	[Theory]
	[InlineData(HttpStatusCode.NoContent)]
	[InlineData(HttpStatusCode.OK)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithASuccessfulResponseWithoutABody_ReturnsNullContent(HttpStatusCode statusCode)
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(statusCode)) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		JsonHttpResponseV1 response = await steps.GetV1Async(new JsonHttpRequestV1("resource"), TestContext.Current.CancellationToken);

		Assert.Equal(statusCode, response.StatusCode);
		Assert.Null(response.Content);
	}

	/// <summary>A whitespace-only body counts as empty as well.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithAWhitespaceOnlyBody_ReturnsNullContent()
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("  \n") }) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		JsonHttpResponseV1 response = await steps.GetV1Async(new JsonHttpRequestV1("resource"), TestContext.Current.CancellationToken);

		Assert.Null(response.Content);
	}

	/// <summary>An empty body is not handed to the path expression evaluator, so a request with a <see cref="JsonHttpRequestV1.PathExpression"/> still yields a null content.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithAPathExpressionAndAnEmptyBody_ReturnsNullContent()
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		JsonHttpResponseV1 response = await steps.GetV1Async(new JsonHttpRequestV1("resource") { PathExpression = "a" }, TestContext.Current.CancellationToken);

		Assert.Null(response.Content);
	}

	/// <summary>A body that carries JSON is still parsed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithAJsonBody_ReturnsParsedContent()
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"a\":1}") }) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		JsonHttpResponseV1 response = await steps.GetV1Async(new JsonHttpRequestV1("resource"), TestContext.Current.CancellationToken);

		Assert.Equal(1, response.Content!["a"]!.GetValue<int>());
	}
}
