// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Rest;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Api;

/// <summary>Publishing, its refusals and its log.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorPublishTests
{
	private static Task<ConnectorAnswer> PublishAsync(ConnectorTestHost host, string? document = null, string name = "crm", IReadOnlyList<string>? scopes = null, string? apiKey = null)
		=> host.SendAsync(HttpMethod.Post, $"default/connectors/{name}", scopes, document ?? ConnectorTestHost.Document(name), apiKey);

	private static string Sha(string document) => WorkflowConnectorVersion.ComputeSha256(document);

	private static WorkflowStepDescriptor[] Steps(int count, string prefix = "Other/step", string? schema = null)
		=> [.. Enumerable.Range(0, count).Select(index => new WorkflowStepDescriptor
		{
			Name = string.Create(CultureInfo.InvariantCulture, $"{prefix}{index}"),
			Version = "V1",
			InputSchema = schema,
		})];

	[Fact]
	public async Task Publish_StoresTheBytesOfTheBody_AndSaysWhereToReadThem()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync();
		string document = "﻿" + ConnectorTestHost.Document() + "\r\n";

		ConnectorAnswer answer = await PublishAsync(host, document);

		Assert.Equal(HttpStatusCode.Created, answer.Status);
		Assert.Equal("/v1/api/default/connectors/crm/versions/1", answer.Location?.OriginalString);
		Assert.Equal(Sha(document), answer.Json.GetProperty("sha256").GetString());
		Assert.Equal(document, (await host.StoredAsync())!.Document);
	}

	[Fact]
	public async Task Publish_WithNoLiveWorker_IsServedToAnUnrestrictedCaller_AndRefusedToARestrictedOne()
	{
		using ConnectorTestHost restricted = new(authorizer: new FakeWorkflowNameAuthorizer("RestPublished/*"));
		using ConnectorTestHost open = new(restricted.Store);

		Assert.Equal(HttpStatusCode.Forbidden, (await PublishAsync(restricted)).Status);
		Assert.Equal(HttpStatusCode.Created, (await PublishAsync(open)).Status);
	}

	[Fact]
	public async Task Publish_OfADocumentTheValidatorRefuses_GivesTheProblems_AndLogsNoneOfIt()
	{
		using ConnectorTestHost host = new();
		string document = ConnectorTestHost.Document(change: static json => json["operations"]!["get"]!["headers"] =
			new JsonObject { ["x-trace"] = "Bearer hunter2hunter2hunter2hunter2" });

		ConnectorAnswer answer = await PublishAsync(host, document);

		Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
		Assert.NotEmpty(answer.Json.GetProperty("problems").EnumerateArray());
		Assert.DoesNotContain("hunter2", answer.Body, StringComparison.Ordinal);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Message.Contains("hunter2", StringComparison.Ordinal)
			|| entry.Message.Contains("things/{id}", StringComparison.Ordinal));
		Assert.Null(await host.StoredAsync());
	}

	[Theory]
	[InlineData("crm", "other")]
	[InlineData("CRM", "crm")]
	public async Task Publish_UnderAnotherName_IsRefused(string route, string documentName)
	{
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await PublishAsync(host, ConnectorTestHost.Document(documentName), route);

		Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
		Assert.Empty(await host.Connectors.ListConnectorsAsync(TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData("validate")]
	[InlineData("Import")]
	public async Task Publish_OfANameTheRoutesTake_IsRefusedByTheValidator(string name)
	{
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await host.SendAsync(HttpMethod.Post, "default/connectors/validate", body: ConnectorTestHost.Document(name));

		Assert.NotEmpty(answer.Json.GetProperty("problems").EnumerateArray());
	}

	[Theory]
	[InlineData("orders/*", "orders", HttpStatusCode.Created)]
	[InlineData("orders/*", "billing", HttpStatusCode.Forbidden)]
	[InlineData("orders/RestPublished/crm/get", "orders", HttpStatusCode.Forbidden)]
	public async Task Publish_NeedsThePatternsToAllowEveryStepNameWithTheKey(string pattern, string key, HttpStatusCode expected)
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer(pattern));
		await host.AddWorkerAsync(key);

		Assert.Equal(expected, (await PublishAsync(host)).Status);
		Assert.Equal(expected == HttpStatusCode.Created, await host.StoredAsync() is not null);
	}

	[Fact]
	public async Task Publish_ByARestrictedCaller_OfANameTheyMayNotUse_TellsNothingAboutIt()
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer("orders/RestPublished/crm/*"));
		await host.AddWorkerAsync("orders");
		await host.SeedAsync("billing");

		ConnectorAnswer held = await PublishAsync(host, name: "billing");
		ConnectorAnswer free = await PublishAsync(host, name: "unused");

		Assert.Equal(HttpStatusCode.Forbidden, held.Status);
		Assert.Equal(held.Status, free.Status);
		Assert.Equal(held.Detail, free.Detail);
	}

	[Fact]
	public async Task Publish_OfAVersionTheHubHolds_IsAConflict_AndKeepsTheFirst()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync();
		Assert.Equal(HttpStatusCode.Created, (await PublishAsync(host)).Status);

		ConnectorAnswer second = await PublishAsync(host, ConnectorTestHost.Document(change: static json => json["title"] = "Changed"));

		Assert.Equal(HttpStatusCode.Conflict, second.Status);
		Assert.Equal(ConnectorTestHost.Document(), (await host.StoredAsync())!.Document);
	}

	[Theory]
	[InlineData(998, HttpStatusCode.Created)]
	[InlineData(999, HttpStatusCode.Conflict)]
	public async Task Publish_LeavesRoomForTheOtherStepsALiveWorkerRegisters(int others, HttpStatusCode expected)
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync(steps: Steps(others));

		// Published step names of the worker do not count against the room.
		await host.AddWorkerAsync(steps: Steps(5, "RestPublished/x/y"));

		Assert.Equal(expected, (await PublishAsync(host)).Status);
	}

	[Fact]
	public async Task Publish_LeavesRoomForTheSchemaBytesOfTheOtherStepsOfALiveWorker()
	{
		using ConnectorTestHost host = new();
		ServiceProvider services = new ServiceCollection().AddRestConnectorPublishing().BuildServiceProvider();
		await using ConfiguredAsyncDisposable servicesRelease = services.ConfigureAwait(true);
		int bytes = services.GetRequiredService<IWorkflowConnectorValidator>().Validate(ConnectorTestHost.Document()).SchemaBytes;

		// Room for one version of the connector and one byte short of two. A stale worker does not count.
		int others = WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES - (2 * bytes) + 1;
		const int COUNT = 34;
		WorkflowStepDescriptor[] steps = [.. Enumerable.Range(0, COUNT).Select(index => new WorkflowStepDescriptor
		{
			Name = string.Create(CultureInfo.InvariantCulture, $"Other/step{index}"),
			Version = "V1",
			InputSchema = SchemaOf((others / COUNT) + (index == 0 ? others % COUNT : 0)),
		})];
		await host.AddWorkerAsync(steps: Steps(999), stale: true);
		await host.AddWorkerAsync(steps: steps);

		Assert.Equal(HttpStatusCode.Created, (await PublishAsync(host)).Status);
		Assert.Equal(HttpStatusCode.Conflict, (await PublishAsync(host, ConnectorTestHost.Document(version: 2))).Status);
	}

	/// <summary>A schema of exactly that many bytes.</summary>
	private static string SchemaOf(int bytes)
	{
		const string START = "{\"description\":\"";
		const string END = "\"}";
		return START + new string('a', bytes - START.Length - END.Length) + END;
	}

	[Theory]
	[InlineData(false, HttpStatusCode.Conflict)]
	[InlineData(true, HttpStatusCode.Created)]
	public async Task Publish_IsRefused_WhileALiveWorkerCannotRunConnectors(bool stale, HttpStatusCode expected)
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync();
		await host.AddWorkerAsync(connectors: false, stale: stale);

		ConnectorAnswer answer = await PublishAsync(host);

		Assert.Equal(expected, answer.Status);
		Assert.Equal(expected == HttpStatusCode.Created, await host.StoredAsync() is not null);
	}

	[Fact]
	public async Task Publish_IsRefused_WhileTheLiveWorkersShowDifferentKeys()
	{
		using ConnectorTestHost host = new();
		await host.AddWorkerAsync("orders");
		await host.AddWorkerAsync("billing");

		Assert.Equal(HttpStatusCode.Conflict, (await PublishAsync(host)).Status);
		Assert.Null(await host.StoredAsync());
	}

	[Fact]
	public async Task Publish_IsRefused_ByAStoreThatKeepsNoWorkerRegistry()
	{
		using ConnectorTestHost host = new(store: new FakeConnectorWorkflowStore());

		ConnectorAnswer answer = await PublishAsync(host);

		Assert.Equal(HttpStatusCode.NotImplemented, answer.Status);
		Assert.Contains("registry", answer.Detail, StringComparison.Ordinal);
		Assert.Equal(0, ((FakeConnectorWorkflowStore)host.Store).Writes);
	}

	[Fact]
	public async Task Publish_Logs_ActorNameVersionAndHash()
	{
		using ConnectorTestHost host = new();

		await PublishAsync(host);

		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal(LogLevel.Information, entry.Level);
		Assert.Equal("publish", entry["Action"]);
		Assert.Equal("crm", entry["Connector"]);
		Assert.Equal("1", entry["Version"]);
		Assert.Equal(Sha(ConnectorTestHost.Document()), entry["Sha256"]);
		Assert.Equal("test-subject", entry["Actor"]);
		Assert.Equal("default", entry["TaskHub"]);
	}

	[Fact]
	public async Task Publish_ByAnApiKey_LogsWhichConfiguredKey_AndNeverTheKey()
	{
		using ConnectorTestHost host = new();

		await PublishAsync(host, apiKey: ConnectorTestHost.PUBLISHER_KEY);

		Assert.Equal("api-key:configured:0", Assert.Single(host.Audit)["Actor"]);
		Assert.Equal("api-key:configured:0", (await host.StoredAsync())!.CreatedBy);
		Assert.DoesNotContain(host.Logs.Entries, static entry => entry.Message.Contains(ConnectorTestHost.PUBLISHER_KEY, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("permission", 403)]
	[InlineData("disabled", 403)]
	[InlineData("size", 413)]
	[InlineData("encoding", 400)]
	[InlineData("document", 400)]
	[InlineData("name", 400)]
	[InlineData("patterns", 403)]
	[InlineData("workers", 409)]
	[InlineData("duplicate", 409)]
	public async Task Publish_LogsEveryRefusal(string reason, int status)
	{
		FakeWorkflowNameAuthorizer? authorizer = reason == "patterns" ? new FakeWorkflowNameAuthorizer("nothing/*") : null;
		using ConnectorTestHost host = new(authorizer: authorizer, publishing: reason != "disabled");
		await host.AddWorkerAsync(connectors: reason != "workers");
		if (reason == "duplicate")
		{
			await host.SeedAsync();
		}

		string? document = reason switch
		{
			"document" => "{}",
			"name" => ConnectorTestHost.Document("other"),
			"size" => new string(' ', WorkflowConnectorLimits.MAX_DOCUMENT_BYTES + 1),
			_ => ConnectorTestHost.Document(),
		};
		ConnectorAnswer answer = reason == "encoding"
			? await host.SendAsync(HttpMethod.Post, "default/connectors/crm", raw: [0xff])
			: await PublishAsync(host, document, scopes: reason == "permission" ? [] : null);

		Assert.Equal(status, (int)answer.Status);
		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Equal("publish", entry["Action"]);
		Assert.Equal("crm", entry["Connector"]);
		Assert.Equal("test-subject", entry["Actor"]);
		Assert.Equal(status.ToString(CultureInfo.InvariantCulture), entry["Status"]);

		// The hash is logged once the body has been read.
		if (reason is "document" or "name" or "patterns" or "workers" or "duplicate")
		{
			Assert.Equal(Sha(document!), entry["Sha256"]);
		}
	}

	[Fact]
	public async Task Publish_WithoutAnyCredential_IsLoggedToo()
	{
		using ConnectorTestHost host = new();

		ConnectorAnswer answer = await PublishAsync(host, apiKey: "no-such-key-at-all-0000000000");

		Assert.Equal(HttpStatusCode.Unauthorized, answer.Status);
		Assert.Equal("anonymous", Assert.Single(host.Audit)["Actor"]);
	}

	[Fact]
	public async Task Publish_WithANameThatIsNoConnectorName_DoesNotLogTheText()
	{
		using ConnectorTestHost host = new();

		await host.SendAsync(HttpMethod.Post, "default/connectors/bad%0Aname", scopes: [], body: "{}");

		Assert.Equal("(invalid)", Assert.Single(host.Audit)["Connector"]);
	}
}
