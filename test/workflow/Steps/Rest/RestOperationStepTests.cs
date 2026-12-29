// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Connections;

using static GoldBull.Workflow.Steps.Rest.RestStepsServer;

namespace GoldBull.Workflow.Steps.Rest;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestOperationStepTests
{
	private const string MARKER = "zq9markersecret";

	[Fact]
	public async Task Run_Get_SendsTheRequestAndReturnsTheBody()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("""{"id":1,"name":"n"}""");
		RestOperationDefinition operation = Get() with { Path = "v1/items/{id}", Query = new Dictionary<string, string> { ["full"] = "true" } };

		JsonNode result = await host.RunAsync(operation, new { id = "a b" });

		ServedRequest request = Assert.Single(host.Server.Requests);
		Assert.Equal(("GET", "/v1/items/a%20b?full=true"), (request.Method, request.Target));
		AssertJson("""{"status":200,"body":{"id":1,"name":"n"},"pages":1,"truncated":false}""", result);
	}

	[Theory]
	[InlineData("text/plain", "plain words", "\"plain words\"")]
	[InlineData("application/json", "", "null")]
	[InlineData("application/json", "not json", "\"not json\"")]
	[InlineData("application/problem+json", "{\"a\":1}", "{\"a\":1}")]
	public async Task Run_Body_IsJsonTextOrNothing(string contentType, string body, string expected)
	{
		using RestStepsHost host = new();
		host.Server.Respond = _ => Response("200 OK", contentType, body);

		JsonNode result = await host.RunAsync(Get());

		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), result["body"]), result.ToJsonString());
	}

	[Fact]
	public async Task Run_Select_SeesStatusBodyAndTheAllowedHeadersOnly()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("""{"a":[1,2]}""", "201 Created", "ETag: \"v1\"", "Set-Cookie: s=1", "Location: /x", "Retry-After: 5");
		RestOperationDefinition operation = Get() with { Output = new RestOutputDefinition { Select = "{ s: status, h: keys(headers), e: headers.etag, a: body.a }" } };

		JsonNode body = (await host.RunAsync(operation))["body"]!;

		Assert.Equal(201, body["s"]!.GetValue<int>());
		Assert.Equal(["content-length", "content-type", "etag", "retry-after"], body["h"]!.AsArray().Select(name => name!.GetValue<string>()).Order(StringComparer.Ordinal));
		Assert.Equal("\"v1\"", body["e"]!.GetValue<string>());
		AssertJson("[1,2]", body["a"]!);
	}

	[Theory]
	[InlineData("Auth:Kind", "Bearer", "Auth:Token")]
	[InlineData("Auth:Kind", "ApiKey", "Auth:Key")]
	public async Task Run_ServiceThatEchoesTheSecret_HasItRedactedEverywhere(string kindKey, string kind, string secretKey)
	{
		List<(string, string?)> settings = [(kindKey, kind), (secretKey, MARKER)];
		if (kind == "ApiKey")
		{
			settings.Add(("Auth:Header", "X-Service-Key"));
		}

		using RestStepsHost host = new([.. settings]);
		host.Server.Respond = static _ => Answer($$$"""{"echo":"{{{MARKER}}}","{{{MARKER}}}":[1,"a {{{MARKER}}} b"],"nested":{"v":"{{{MARKER}}}"}}""", "200 OK", "ETag: " + MARKER);
		RestOperationDefinition operation = Get() with { Output = new RestOutputDefinition { Select = "{ all: body, etag: headers.etag, keys: keys(body) }" } };

		JsonNode result = await host.RunAsync(operation);

		Assert.Contains(MARKER, Assert.Single(host.Server.Requests).Head, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, result.ToJsonString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Run_ServiceThatEchoesASecretBaseAddress_HasItRedacted()
	{
		using RestStepsHost host = new((":Test:Address", "http://127.0.0.1:1/private-zq9-path/"), ("BaseAddress", "secret:config:Test:Address"));
		using RestStepsHost probe = new();
		string address = probe.Server.Address + "private-zq9-path/";
		using RestStepsHost secret = new((":Test:Address", address), ("BaseAddress", "secret:config:Test:Address"));
		probe.Server.Respond = _ => Answer($$"""{"self":"{{address}}items/1"}""");

		JsonNode result = await secret.RunAsync(Get());

		Assert.DoesNotContain("private-zq9-path", result.ToJsonString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Run_ConnectionOfAnotherType_FailsBeforeAnyRequest()
	{
		using RestStepsHost host = new(("Type", "smtp"));

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(Get())).ConfigureAwait(true);

		Assert.Equal(("crm", "op", null), (failure.Connector, failure.Operation, failure.Status));
		Assert.Empty(host.Server.Requests);
	}

	[Theory]
	[InlineData("AllowedSteps:0", "Rest/other/op")]
	[InlineData("AllowedSteps:0", "Rest/crm/o")]
	public async Task Run_StepTheConnectionDoesNotAdmit_FailsBeforeAnyRequest(string key, string pattern)
	{
		using RestStepsHost host = new((key, pattern));

		await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(Get())).ConfigureAwait(true);

		Assert.Empty(host.Server.Requests);
	}

	[Fact]
	public async Task Run_ConnectionOfAGuardedType_FailsBeforeAnyRequest()
	{
		using RestStepsHost host = new(services => services.AddSingleton(new GuardedConnectionType("http", ["Owner/"])));

		await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(Get())).ConfigureAwait(true);

		Assert.Empty(host.Server.Requests);
	}

	[Fact]
	public async Task Run_UnknownConnection_FailsWithoutARequest()
	{
		using RestStepsHost host = new();

		await Assert.ThrowsAsync<RestOperationException>(
			() => host.Step(Get()).Run(RestStepsHost.Context(), RestStepsHost.Input(null, connection: "nothing"))).ConfigureAwait(true);

		Assert.Empty(host.Server.Requests);
	}

	[Theory]
	[InlineData("")]
	[InlineData("{}")]
	[InlineData("[]")]
	[InlineData("[1]")]
	[InlineData("[\"crm\",[1]]")]
	[InlineData("[\"crm\",{},1]")]
	[InlineData("[\"crm\",{},null,4]")]
	public async Task Run_InputThatIsNoConnectionArgumentsAndKey_Fails(string input)
	{
		using RestStepsHost host = new();

		await Assert.ThrowsAsync<RestOperationException>(() => host.Step(Get()).Run(RestStepsHost.Context(), input)).ConfigureAwait(true);

		Assert.Empty(host.Server.Requests);
	}

	[Fact]
	public async Task Run_ArgumentsThatBreakTheSchema_FailNamingThePathAndNotTheValue()
	{
		using RestStepsHost host = new();
		RestOperationDefinition operation = Get() with
		{
			Input = JsonElement.Parse("""{"type":"object","properties":{"id":{"type":"string","maxLength":3}},"required":["id"],"additionalProperties":false}"""),
		};

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation, new { id = MARKER })).ConfigureAwait(true);

		Assert.Contains("id", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(host.Server.Requests);
	}

	[Theory]
	[InlineData("Auth:Header", "x-service-key", "header")]
	[InlineData("Auth:Header", "X_Service_Key", "header")]
	[InlineData("Auth:Header", "x-service-key", "idempotency")]
	[InlineData("Auth:QueryParameter", "SIG", "query")]
	[InlineData("Auth:QueryParameter", "sig", "paging")]
	public async Task Run_DefinitionThatSetsTheApiKeyOfTheConnection_FailsBeforeAnyRequest(string setting, string name, string where)
	{
		using RestStepsHost host = new(("Auth:Kind", "ApiKey"), ("Auth:Key", MARKER), (setting, name));
		RestOperationDefinition operation = where switch
		{
			"header" => Get() with { Headers = new Dictionary<string, string> { ["X-Service-Key"] = "{a}" } },
			"idempotency" => new RestOperationDefinition { Method = "POST", Path = "v1", IdempotencyHeader = "X-Service-Key" },
			"query" => Get() with { Query = new Dictionary<string, string> { ["sig"] = "{a}" } },
			_ => Get() with { Paging = new RestPagingDefinition { Style = PagingStyle.Offset, Parameter = "SIG", MaxPages = 1, MaxItems = 1 } },
		};

		await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation, key: where == "idempotency" ? "k" : null)).ConfigureAwait(true);

		Assert.Empty(host.Server.Requests);
	}

	[Fact]
	public async Task Run_ResponseOverTheSizeSetting_Fails()
	{
		using RestStepsHost host = new(("MaxResponseBytes", "100"));
		host.Server.Respond = static _ => Answer($"\"{new string('a', 200)}\"");

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(Get())).ConfigureAwait(true);

		Assert.Equal(200, failure.Status);
	}

	[Fact]
	public async Task Run_SelectionThatGrowsOverTheSizeSetting_FailsAndCutsNothing()
	{
		using RestStepsHost host = new(("MaxResponseBytes", "300"));
		host.Server.Respond = static _ => Answer($"\"{new string('a', 150)}\"");
		RestOperationDefinition operation = Get() with { Output = new RestOutputDefinition { Select = "[body, body, body]" } };

		await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Run_SelectionThatFails_NamesNoValue()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer($$"""{"v":"{{MARKER}}"}""");
		RestOperationDefinition operation = Get() with { Output = new RestOutputDefinition { Select = "abs(body.v)" } };

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(operation)).ConfigureAwait(true);

		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
	}

	private static RestOperationDefinition Get() => new() { Method = "GET", Path = "v1" };

	private static void AssertJson(string expected, JsonNode actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), actual.ToJsonString());
}
