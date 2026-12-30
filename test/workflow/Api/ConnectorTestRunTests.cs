// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Api;

/// <summary>The test route, its refusals and its log.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorTestRunTests
{
	private const string SECRET_ARGUMENT = "s3cret-argument-value";

	private static Task<ConnectorAnswer> RunAsync(ConnectorTestHost host, string connection = "crm-prod", string name = "crm", int version = 1, string operation = "get", string? body = null)
		=> host.SendAsync(
			HttpMethod.Post,
			string.Create(CultureInfo.InvariantCulture, $"default/connectors/{name}/versions/{version}/operations/{operation}/test"),
			body: body ?? JsonSerializer.Serialize(new { connection, arguments = new { id = SECRET_ARGUMENT } }));

	private static async Task<ConnectorTestHost> HostAsync(string? key = "orders", FakeWorkflowNameAuthorizer? authorizer = null)
	{
		ConnectorTestHost host = new(authorizer: authorizer);
		await host.AddWorkerAsync(key).ConfigureAwait(false);
		await host.SeedAsync().ConfigureAwait(false);
		return host;
	}

	/// <summary>The one start the client got: its instance id and its input.</summary>
	private static (string InstanceId, string Input) Started(ConnectorTestHost host)
	{
		string call = Assert.Single(host.Client.Calls);
		string[] parts = call.Split(':', 3);
		Assert.Equal("start", parts[0]);
		return (parts[1], parts[2]);
	}

	[Fact]
	public async Task Test_StartsTheTestWorkflowOfTheHubsKey_WithTheOperationAndTheConnection()
	{
		using ConnectorTestHost host = await HostAsync();

		ConnectorAnswer answer = await RunAsync(host);

		Assert.Equal(HttpStatusCode.Created, answer.Status);
		(string instanceId, string input) = Started(host);
		Assert.Equal(instanceId, answer.Json.GetProperty("instanceId").GetString());
		Assert.Equal($"/v1/api/default/workflows/{instanceId}", answer.Location?.OriginalString);
		Assert.Equal("orders/RestPublished/ConnectorTest", host.Client.LastStart?.Name);
		Assert.Equal("V1", host.Client.LastStart?.Version);
		Assert.Contains("\"connector\":\"crm\"", input, StringComparison.Ordinal);
		Assert.Contains("\"version\":1", input, StringComparison.Ordinal);
		Assert.Contains("\"operation\":\"get\"", input, StringComparison.Ordinal);
		Assert.Contains("\"connection\":\"crm-prod\"", input, StringComparison.Ordinal);
		Assert.Contains(SECRET_ARGUMENT, input, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Test_AnswersTheSame_ForAnyConnectionName()
	{
		using ConnectorTestHost host = await HostAsync();

		ConnectorAnswer first = await RunAsync(host, "a-connection-that-exists");
		ConnectorAnswer second = await RunAsync(host, "no-such-connection");

		Assert.Equal(HttpStatusCode.Created, first.Status);
		Assert.Equal(first.Status, second.Status);
		Assert.DoesNotContain("a-connection-that-exists", first.Body, StringComparison.Ordinal);
		Assert.DoesNotContain("no-such-connection", second.Body, StringComparison.Ordinal);

		await host.Connectors.SetConnectorStatusAsync("crm", 1, WorkflowConnectorStatus.Blocked, "seed", TestContext.Current.CancellationToken);
		ConnectorAnswer refusedFirst = await RunAsync(host, "a-connection-that-exists");
		ConnectorAnswer refusedSecond = await RunAsync(host, "no-such-connection");

		Assert.Equal(HttpStatusCode.Conflict, refusedFirst.Status);
		Assert.Equal(refusedFirst.Body[..refusedFirst.Body.IndexOf("traceId", StringComparison.Ordinal)], refusedSecond.Body[..refusedSecond.Body.IndexOf("traceId", StringComparison.Ordinal)]);
	}

	[Fact]
	public async Task Test_OfARetiredVersion_Runs()
	{
		using ConnectorTestHost host = await HostAsync();
		await host.Connectors.SetConnectorStatusAsync("crm", 1, WorkflowConnectorStatus.Retired, "seed", TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Created, (await RunAsync(host)).Status);
	}

	[Theory]
	[InlineData("crm", 9, "get", HttpStatusCode.NotFound)]
	[InlineData("nothing", 1, "get", HttpStatusCode.NotFound)]
	[InlineData("crm", 1, "nothing", HttpStatusCode.NotFound)]
	public async Task Test_OfSomethingTheHubDoesNotHold_IsNotFound(string name, int version, string operation, HttpStatusCode expected)
	{
		using ConnectorTestHost host = await HostAsync();

		Assert.Equal(expected, (await RunAsync(host, name: name, version: version, operation: operation)).Status);
		Assert.Empty(host.Client.Calls);
	}

	[Theory]
	[InlineData("none", HttpStatusCode.Conflict)]
	[InlineData("stale", HttpStatusCode.Conflict)]
	[InlineData("incapable", HttpStatusCode.Conflict)]
	[InlineData("two keys", HttpStatusCode.Conflict)]
	public async Task Test_NeedsLiveWorkersThatAllRunConnectorsUnderOneKey(string workers, HttpStatusCode expected)
	{
		using ConnectorTestHost host = new();
		await host.SeedAsync();
		switch (workers)
		{
			case "stale":
				await host.AddWorkerAsync(stale: true);
				break;
			case "incapable":
				await host.AddWorkerAsync();
				await host.AddWorkerAsync(connectors: false);
				break;
			case "two keys":
				await host.AddWorkerAsync("orders");
				await host.AddWorkerAsync("billing");
				break;
			default:
				break;
		}

		Assert.Equal(expected, (await RunAsync(host)).Status);
		Assert.Empty(host.Client.Calls);
	}

	[Theory]
	[InlineData("orders/*", true)]
	[InlineData("billing/*", false)]
	[InlineData("orders/RestPublished/crm/get", false)]
	[InlineData("orders/RestPublished/ConnectorTest", false)]
	public async Task Test_NeedsThePatternsToAllowTheWorkflowAndTheStep(string pattern, bool allowed)
	{
		using ConnectorTestHost host = await HostAsync(authorizer: new FakeWorkflowNameAuthorizer(pattern));

		ConnectorAnswer held = await RunAsync(host);
		ConnectorAnswer missing = await RunAsync(host, name: "nothing");

		Assert.Equal(allowed ? HttpStatusCode.Created : HttpStatusCode.Forbidden, held.Status);
		if (!allowed)
		{
			Assert.Equal(missing.Status, held.Status);
			Assert.Equal(missing.Detail, held.Detail);
			Assert.Empty(host.Client.Calls);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("{}")]
	[InlineData("""{"connection":" "}""")]
	[InlineData("""{"connection":"c","arguments":[1]}""")]
	[InlineData("""{"connection":1}""")]
	[InlineData("not json")]
	public async Task Test_WithoutAConnectionOrWithArgumentsThatAreNoObject_IsABadRequest(string body)
	{
		using ConnectorTestHost host = await HostAsync();

		Assert.Equal(HttpStatusCode.BadRequest, (await RunAsync(host, body: body)).Status);
		Assert.Empty(host.Client.Calls);
	}

	[Fact]
	public async Task Test_WithABodyOverTheLimit_IsRefused()
	{
		using ConnectorTestHost host = await HostAsync();

		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await RunAsync(host, body: new string(' ', (1024 * 1024) + 1))).Status);
	}

	[Theory]
	[InlineData("accepted", 201)]
	[InlineData("blocked", 409)]
	[InlineData("unknown", 404)]
	[InlineData("patterns", 403)]
	[InlineData("workers", 409)]
	[InlineData("body", 400)]
	public async Task Test_LogsEveryOutcome_WithoutArgumentsOrConnection(string outcome, int status)
	{
		FakeWorkflowNameAuthorizer? authorizer = outcome == "patterns" ? new FakeWorkflowNameAuthorizer("nothing/*") : null;
		using ConnectorTestHost host = await HostAsync(authorizer: authorizer);
		if (outcome == "blocked")
		{
			await host.Connectors.SetConnectorStatusAsync("crm", 1, WorkflowConnectorStatus.Blocked, "seed", TestContext.Current.CancellationToken);
		}
		else if (outcome == "workers")
		{
			await host.AddWorkerAsync(connectors: false);
		}

		ConnectorAnswer answer = await RunAsync(
			host, version: outcome == "unknown" ? 9 : 1, body: outcome == "body" ? "{\"connection\":\"\"}" : null);

		Assert.Equal(status, (int)answer.Status);
		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal("test", entry["Action"]);
		Assert.Equal("crm", entry["Connector"]);
		Assert.Equal("test-subject", entry["Actor"]);
		if (outcome is "accepted" or "blocked")
		{
			Assert.Equal(WorkflowConnectorVersion.ComputeSha256(ConnectorTestHost.Document()), entry["Sha256"]);
		}

		Assert.DoesNotContain(host.Logs.Entries, static log => log.Message.Contains(SECRET_ARGUMENT, StringComparison.Ordinal)
			|| log.Message.Contains("crm-prod", StringComparison.Ordinal));
	}

	[Fact]
	public async Task Test_WithoutThePermission_IsLogged()
	{
		using ConnectorTestHost host = await HostAsync();

		await host.SendAsync(HttpMethod.Post, "default/connectors/crm/versions/1/operations/get/test", [Security.WorkflowApiPolicies.CONNECTORS_PUBLISH], "{}");

		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal("403", entry["Status"]);
		Assert.Equal("test", entry["Action"]);
	}
}
