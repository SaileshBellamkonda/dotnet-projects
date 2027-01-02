// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Api;

/// <summary>List, view, validate and import, and what a caller restricted to some names sees of them.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorReadTests
{
	private static FakeWorkflowNameAuthorizer Orders() => new("orders/*");

	[Fact]
	public async Task List_GivesEveryVersionWithItsStatusAndNoDocument()
	{
		using ConnectorTestHost host = new();
		await host.SeedAsync();
		await host.SeedAsync("billing", 2);

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Get, "default/connectors");

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		Assert.Equal(["billing", "crm"], answer.Json.EnumerateArray().Select(static row => row.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
		Assert.Equal("Active", answer.Json[0].GetProperty("status").GetString());
		Assert.DoesNotContain("things", answer.Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task View_GivesTheDocumentAndTheStepNamesWithTheKeyOfTheLiveWorkers()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync("orders");
		WorkflowConnectorVersion stored = await host.SeedAsync();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1");

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		Assert.Equal(ConnectorTestHost.Document(), answer.Json.GetProperty("document").GetString());
		Assert.Equal(stored.Sha256, answer.Json.GetProperty("connector").GetProperty("sha256").GetString());
		Assert.True(answer.Json.GetProperty("stepNamesKeyed").GetBoolean());
		Assert.Equal(["orders/RestPublished/crm/get", "orders/RestPublished/crm/create"], answer.Json.GetProperty("stepNames").EnumerateArray().Select(static name => name.GetString()));
		Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/2")).Status);
	}

	[Fact]
	public async Task View_WithNoLiveWorker_MarksTheNamesAsWithoutAKey()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync("orders", stale: true);
		await host.SeedAsync();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1");

		Assert.False(answer.Json.GetProperty("stepNamesKeyed").GetBoolean());
		Assert.Equal(["RestPublished/crm/get", "RestPublished/crm/create"], answer.Json.GetProperty("stepNames").EnumerateArray().Select(static name => name.GetString()));
	}

	[Fact]
	public async Task View_OfAStoredDocumentTheLoaderRefuses_IsStillShownToAnUnrestrictedCaller_ButNotToARestrictedOne()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync("orders");
		await host.SeedAsync(document: "{}");
		using ConnectorTestHost restricted = new(host.Store, Orders());

		ConnectorAnswer open = await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1");

		Assert.Equal(HttpStatusCode.OK, open.Status);
		Assert.Empty(open.Json.GetProperty("stepNames").EnumerateArray());
		Assert.Equal(HttpStatusCode.NotFound, (await restricted.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1")).Status);
		Assert.Empty((await restricted.SendAsync(HttpMethod.Get, "default/connectors")).Json.EnumerateArray());
	}

	[Theory]
	[InlineData("orders", "orders/*", true)]
	[InlineData("orders", "orders/RestPublished/crm/*", true)]
	[InlineData("orders", "orders/RestPublished/crm/get", false)]
	[InlineData("billing", "orders/*", false)]
	[InlineData(null, "orders/*", false)]
	[InlineData(null, "RestPublished/crm/*", true)]
	public async Task Restricted_Caller_SeesAConnectorOnlyWhenEveryStepNameWithTheKeyIsAllowed(string? key, string pattern, bool sees)
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer(pattern));
		await host.AddWorkerAsync(key);
		await host.SeedAsync();

		ConnectorAnswer list = await host.SendAsync(HttpMethod.Get, "default/connectors");
		ConnectorAnswer view = await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1");
		ConnectorAnswer missing = await host.SendAsync(HttpMethod.Get, "default/connectors/nothing/versions/1");

		Assert.Equal(sees ? 1 : 0, list.Json.GetArrayLength());
		Assert.Equal(sees ? HttpStatusCode.OK : HttpStatusCode.NotFound, view.Status);
		if (!sees)
		{
			// A hidden connector answers exactly as a missing one.
			Assert.Equal(missing.Status, view.Status);
			Assert.Equal(missing.Detail, view.Detail);
		}
	}

	[Theory]
	[InlineData("*", 1)]
	[InlineData("RestPublished/*", 0)]
	public async Task WithNoLiveWorker_OnlyAnUnrestrictedCallerSeesAnything(string pattern, int seen)
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer(pattern));
		await host.AddWorkerAsync(stale: true);
		await host.SeedAsync();

		Assert.Equal(seen, (await host.SendAsync(HttpMethod.Get, "default/connectors")).Json.GetArrayLength());
		Assert.Equal(seen == 1 ? HttpStatusCode.OK : HttpStatusCode.NotFound, (await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1")).Status);
	}

	[Fact]
	public async Task Restricted_Caller_WhileTheLiveWorkersShowTwoKeys_SeesNothing()
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer("orders/*", "billing/*"));
		await host.AddWorkerAsync("orders");
		await host.AddWorkerAsync("billing");
		await host.SeedAsync();

		Assert.Empty((await host.SendAsync(HttpMethod.Get, "default/connectors")).Json.EnumerateArray());
		Assert.Equal(HttpStatusCode.NotFound, (await host.SendAsync(HttpMethod.Get, "default/connectors/crm/versions/1")).Status);
	}

	[Fact]
	public async Task Validate_GivesWhatPublishingWouldAdd_AndStoresNothing()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync("orders");

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/validate", body: ConnectorTestHost.Document());

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		Assert.Empty(answer.Json.GetProperty("problems").EnumerateArray());
		Assert.Equal("crm", answer.Json.GetProperty("name").GetString());
		Assert.Equal(2, answer.Json.GetProperty("stepCount").GetInt32());
		Assert.True(answer.Json.GetProperty("stepNamesKeyed").GetBoolean());
		Assert.Equal("orders/RestPublished/crm/get", answer.Json.GetProperty("stepNames")[0].GetString());
		Assert.Empty(await host.Connectors.ListConnectorsAsync(TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task Validate_GivesTheProblemsOfARefusedDocument()
	{
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/validate", body: "{}");

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		Assert.NotEmpty(answer.Json.GetProperty("problems").EnumerateArray());
	}

	[Fact]
	public async Task Validate_ByARestrictedCallerOutsideTheirNames_IsForbidden_AndShowsNoKey()
	{
		using ConnectorTestHost host = new(authorizer: Orders());
		await host.AddWorkerAsync("billing");

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/validate", body: ConnectorTestHost.Document());

		Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
		Assert.DoesNotContain("billing", answer.Body, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("default/connectors/validate", ConnectorLimit.Document)]
	[InlineData("default/connectors/crm", ConnectorLimit.Document)]
	[InlineData("default/connectors/import?name=crm", ConnectorLimit.Import)]
	public async Task Body_OverTheSizeLimit_IsRefused(string route, ConnectorLimit limit)
	{
		using ConnectorTestHost host = new();
		int most = limit == ConnectorLimit.Import ? WorkflowConnectorLimits.MAX_IMPORT_BYTES : WorkflowConnectorLimits.MAX_DOCUMENT_BYTES;
		byte[] body = new byte[most + 1];
		Array.Fill(body, (byte)' ');

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, route, raw: body);

		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, answer.Status);
	}

	[Fact]
	public async Task Body_ThatIsNotUtf8_IsRefused()
	{
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/crm", raw: [(byte)'{', 0xff, (byte)'}']);

		Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
	}

	[Fact]
	public async Task Import_DraftsFromTheBody_AndStoresNothing()
	{
		using ConnectorTestHost host = new();
		// Block style, so that the YAML reading of the importer is what is used.
		byte[] yaml = Encoding.UTF8.GetBytes(string.Join(
			'\n',
			"openapi: 3.0.3",
			"info: { title: Invented, version: \"1\" }",
			"paths:",
			"  /things:",
			"    get:",
			"      operationId: listThings",
			"      responses: { \"200\": { description: ok } }",
			"  /others:",
			"    get:",
			"      operationId: listOthers",
			"      responses: { \"200\": { description: ok } }"));

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/import?name=things&version=4&operation=listThings", raw: yaml);

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		string document = answer.Json.GetProperty("document").GetString()!;
		Assert.Contains("listThings", document, StringComparison.Ordinal);
		Assert.DoesNotContain("listOthers", document, StringComparison.Ordinal);
		Assert.Contains("\"version\":4", document, StringComparison.Ordinal);
		Assert.Empty(answer.Json.GetProperty("errors").EnumerateArray());
		Assert.Empty(await host.Connectors.ListConnectorsAsync(TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task Import_OfADocumentWithoutAName_IsABadRequest()
	{
		using ConnectorTestHost host = new();

		Assert.Equal(HttpStatusCode.BadRequest, (await host.SendAsync(HttpMethod.Post, "default/connectors/import", body: "{}")).Status);
	}

	[Fact]
	public async Task Import_OfAHostileDocument_GivesErrorsAndNoDraft()
	{
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/import?name=x", body: "a: &x [1]\nb: *x\n");

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		Assert.NotEmpty(answer.Json.GetProperty("errors").EnumerateArray());
		Assert.True(!answer.Json.TryGetProperty("document", out System.Text.Json.JsonElement document) || document.ValueKind == System.Text.Json.JsonValueKind.Null);
	}
}

/// <summary>Which size limit a route has.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A parameter of a public xUnit test method.")]
public enum ConnectorLimit
{
	Document,
	Import,
}
