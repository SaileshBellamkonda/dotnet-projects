// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Covers <c>Http/GraphQL</c>. The shape of the request and of the answer is the one of GraphQL over HTTP: a JSON object with <c>query</c>,
/// <c>variables</c> and <c>operationName</c>, answered with <c>data</c> and <c>errors</c>, where errors can come with any status.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsGraphQLTests
{
	private const string QUERY = "query Order($id: ID!) { order(id: $id) { total } }";

	private const string FAILED_ANSWER =
		"""{"data":{"order":null},"errors":[{"message":"order not found","path":["order"],"extensions":{"code":"NOT_FOUND"}},{"message":"second"}]}""";

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task TheOperation_IsPostedAsJson_AndTheDataIsReturned()
	{
		using HttpStepsHost host = new() { Respond = static () => Answer("""{"data":{"order":{"total":12.5}}}""") };

		HttpGraphQLResultV1 result = await host.GraphQLAsync(
			new HttpGraphQLRequestV1("crm", QUERY, new JsonObject { ["id"] = "42" }, "Order", "graphql"), Cancel).ConfigureAwait(true);

		(HttpRequestMessage request, string? body) = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, request.Method);
		Assert.Equal(HttpStepsHost.BASE_ADDRESS + "graphql", request.RequestUri!.AbsoluteUri);
		Assert.Equal("application/json; charset=utf-8", request.Content!.Headers.ContentType!.ToString());
		Assert.Equal(["application/graphql-response+json", "application/json"], request.Headers.Accept.Select(static type => type.MediaType));
		Assert.True(JsonNode.DeepEquals(
			new JsonObject { ["query"] = QUERY, ["variables"] = new JsonObject { ["id"] = "42" }, ["operationName"] = "Order" }, JsonNode.Parse(body!)));
		Assert.Equal(200, result.StatusCode);
		Assert.Equal("""{"order":{"total":12.5}}""", result.Data!.ToJsonString());
		Assert.Empty(result.Errors);
	}

	[Fact]
	public async Task VariablesAndOperationName_AreLeftOut_WhenThereAreNone()
	{
		using HttpStepsHost host = new() { Respond = static () => Answer("""{"data":null}""") };

		HttpGraphQLResultV1 result = await host.GraphQLAsync(
			new HttpGraphQLRequestV1("crm", "{ ping }", Headers: new Dictionary<string, string> { ["Accept"] = "application/json", ["X-Trace"] = "1" }), Cancel)
			.ConfigureAwait(true);

		(HttpRequestMessage request, string? body) = Assert.Single(host.Sent);
		Assert.Equal("""{"query":"{ ping }"}""", body);
		Assert.Equal("application/json", Assert.Single(request.Headers.Accept).MediaType);
		Assert.Equal("1", Assert.Single(request.Headers.GetValues("X-Trace")));
		Assert.Null(result.Data);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task Errors_FailTheStep_WithTheirNumberAndTheFirstMessage(HttpStatusCode status)
	{
		using HttpStepsHost host = new() { Respond = () => Answer(FAILED_ANSWER, status) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY), Cancel)).ConfigureAwait(true);

		Assert.Contains("2 error(s)", failure.Message, StringComparison.Ordinal);
		Assert.Contains("order not found", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("second", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ALongErrorMessage_IsCutInTheFailure()
	{
		using HttpStepsHost host = new() { Respond = static () => Answer("{\"errors\":[{\"message\":\"" + new string('a', 5000) + "\"}]}") };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY), Cancel)).ConfigureAwait(true);

		Assert.InRange(failure.Message.Length, 500, 700);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.BadRequest)]
	public async Task AllowedErrors_AreReturnedWithTheData(HttpStatusCode status)
	{
		using HttpStepsHost host = new() { Respond = () => Answer(FAILED_ANSWER, status) };

		HttpGraphQLResultV1 result = await host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY) { AllowErrors = true }, Cancel).ConfigureAwait(true);

		Assert.Equal((int)status, result.StatusCode);
		Assert.Equal("""{"order":null}""", result.Data!.ToJsonString());
		Assert.Equal(["order not found", "second"], result.Errors.Select(static error => error.Message));
		Assert.Equal("""["order"]""", result.Errors[0].Path!.ToJsonString());
		Assert.Equal("""{"code":"NOT_FOUND"}""", result.Errors[0].Extensions!.ToJsonString());
		Assert.Null(result.Errors[1].Path);
		Assert.Null(result.Errors[1].Extensions);
	}

	// An error of a few bytes becomes an object with three members in the result, so the number of errors is bounded.
	[Fact]
	public async Task AllowedErrors_UpToTheLimit_AreAllReturned()
	{
		using HttpStepsHost host = new() { Respond = static () => Answer(Errors(1000)) };

		HttpGraphQLResultV1 result = await host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY) { AllowErrors = true }, Cancel).ConfigureAwait(true);

		Assert.Equal(1000, result.Errors.Count);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.BadRequest)]
	public async Task MoreErrorsThanAResultKeeps_FailTheStep(HttpStatusCode status)
	{
		using HttpStepsHost host = new() { Respond = () => Answer(Errors(1001), status) };

		ConnectionException allowed = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY) { AllowErrors = true }, Cancel)).ConfigureAwait(true);
		StepFailureException refused = await Assert.ThrowsAsync<StepFailureException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, allowed.Reason);
		Assert.Equal((int)status, allowed.StatusCode);
		Assert.Contains("1001 error(s)", refused.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""{"data":{"a":1},"errors":[]}""")]
	[InlineData("""{"data":{"a":1},"errors":null}""")]
	public async Task AnEmptyErrorList_IsNoError(string body)
	{
		using HttpStepsHost host = new() { Respond = () => Answer(body) };

		HttpGraphQLResultV1 result = await host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY), Cancel).ConfigureAwait(true);

		Assert.Empty(result.Errors);
	}

	// An answer that cannot be read as GraphQL must not pass for one without errors.
	[Theory]
	[InlineData("done")]
	[InlineData("[1]")]
	[InlineData("{}")]
	[InlineData("""{"errors":"broken"}""")]
	[InlineData("""{"data":{},"errors":{"message":"broken"}}""")]
	[InlineData("")]
	public async Task AnAnswerThatIsNoGraphQLAnswer_FailsTheStep(string body)
	{
		using HttpStepsHost host = new() { Respond = () => Answer(body) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY) { AllowErrors = true }, Cancel)).ConfigureAwait(true);

		Assert.Contains("no GraphQL answer", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, """{"errors":[{"message":"who are you"}]}""", ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden, "no", ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError, "who are you", ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.BadGateway, """{"data":{}}""", ConnectionFailureReason.Rejected)]
	public async Task AnErrorStatusWithoutGraphQLErrors_FailsWithTheStatusOnly(HttpStatusCode status, string body, ConnectionFailureReason reason)
	{
		using HttpStepsHost host = new() { Respond = () => Answer(body, status) };

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY) { AllowErrors = true }, Cancel)).ConfigureAwait(true);

		Assert.Equal(reason, failure.Reason);
		Assert.Equal((int)status, failure.StatusCode);
		Assert.DoesNotContain("who are you", failure.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK, ConnectionFailureReason.ResponseTooLarge)]
	[InlineData(HttpStatusCode.InternalServerError, ConnectionFailureReason.Rejected)]
	public async Task AnAnswerAboveTheInlineLimit_FailsTheStep(HttpStatusCode status, ConnectionFailureReason reason)
	{
		using HttpStepsHost host = new(static options => options.MaxInlineBytes = 16)
		{
			Respond = () => Answer("""{"data":"0123456789"}""", status),
		};

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", QUERY), Cancel)).ConfigureAwait(true);

		Assert.Equal(reason, failure.Reason);
	}

	[Theory]
	[InlineData(" ", "graphql", null)]
	[InlineData("{ a }", "../graphql", null)]
	[InlineData("{ a }", "https://other.example.test/", null)]
	[InlineData("{ a }", "graphql", "Authorization")]
	public async Task ARequestThatCannotBeSent_IsRefused_AndNothingIsSent(string query, string path, string? header)
	{
		using HttpStepsHost host = new();
		Dictionary<string, string>? headers = header is null ? null : new() { [header] = "x" };

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => host.GraphQLAsync(new HttpGraphQLRequestV1("crm", query, Path: path, Headers: headers), Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ARequestThroughAGuardedConnection_IsRefused_AndNothingIsSent()
	{
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "application/json", """{"data":{}}"""));
		await using ServiceProvider services = HttpStepsPipeline.Create(
			server.Address, services: static collection => collection.AddSingleton(new GuardedConnectionType("http", ["Other/"])));

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.GraphQLAsync(services, new HttpGraphQLRequestV1("crm", QUERY), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, failure.Reason);
		Assert.Equal(0, server.Requests);
	}

	private static string Errors(int count) => "{\"errors\":[" + string.Join(',', Enumerable.Repeat("{}", count)) + "]}";

	private static HttpResponseMessage Answer(string body, HttpStatusCode status = HttpStatusCode.OK)
		=> new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
}
