// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>Retiring and blocking, their refusals and their log.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorStatusTests
{
	private static Task<ConnectorAnswer> ChangeAsync(ConnectorTestHost host, string action, string name = "crm", int version = 1)
		=> host.SendAsync(HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"default/connectors/{name}/versions/{version}/{action}"));

	[Theory]
	[InlineData("retire", WorkflowConnectorStatus.Retired)]
	[InlineData("block", WorkflowConnectorStatus.Blocked)]
	public async Task Change_SetsTheStatus_AndIsLoggedWithTheHash(string action, WorkflowConnectorStatus status)
	{
		using ConnectorTestHost host = new();
		WorkflowConnectorVersion seeded = await host.SeedAsync();

		ConnectorAnswer answer = await ChangeAsync(host, action);

		Assert.Equal(HttpStatusCode.OK, answer.Status);
		Assert.Equal(status.ToString(), answer.Json.GetProperty("status").GetString());
		Assert.Equal(status, (await host.StoredAsync())!.Status);
		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal(LogLevel.Information, entry.Level);
		Assert.Equal(action, entry["Action"]);
		Assert.Equal("crm", entry["Connector"]);
		Assert.Equal("1", entry["Version"]);
		Assert.Equal(seeded.Sha256, entry["Sha256"]);
		Assert.Equal("test-subject", entry["Actor"]);
	}

	[Fact]
	public async Task Retire_OfABlockedVersion_IsAConflict_AndIsLogged()
	{
		using ConnectorTestHost host = new();
		await host.SeedAsync();
		await ChangeAsync(host, "block");

		ConnectorAnswer answer = await ChangeAsync(host, "retire");

		Assert.Equal(HttpStatusCode.Conflict, answer.Status);
		Assert.Equal(WorkflowConnectorStatus.Blocked, (await host.StoredAsync())!.Status);
		ConnectorLog entry = host.Audit[^1];
		Assert.Equal("409", entry["Status"]);
		Assert.Equal(WorkflowConnectorVersion.ComputeSha256(ConnectorTestHost.Document()), entry["Sha256"]);
	}

	[Theory]
	[InlineData("retire", "crm", 9)]
	[InlineData("block", "nothing", 1)]
	public async Task Change_OfAnUnknownVersion_IsNotFound_AndIsLogged(string action, string name, int version)
	{
		using ConnectorTestHost host = new();
		await host.SeedAsync();

		Assert.Equal(HttpStatusCode.NotFound, (await ChangeAsync(host, action, name, version)).Status);
		Assert.Equal("404", Assert.Single(host.Audit)["Status"]);
	}

	[Theory]
	[InlineData("orders/*", "orders", true)]
	[InlineData("orders/*", "billing", false)]
	[InlineData("orders/RestPublished/crm/get", "orders", false)]
	public async Task Restricted_Caller_ChangesOnlyAConnectorWhoseStepNamesAreAllAllowed(string pattern, string key, bool allowed)
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer(pattern));
		await host.AddWorkerAsync(key);
		await host.SeedAsync();

		ConnectorAnswer held = await ChangeAsync(host, "block");
		ConnectorAnswer missing = await ChangeAsync(host, "block", "nothing");

		Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.NotFound, held.Status);
		Assert.Equal(allowed ? WorkflowConnectorStatus.Blocked : WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
		if (!allowed)
		{
			Assert.Equal(missing.Status, held.Status);
			Assert.Equal(missing.Detail, held.Detail);
			Assert.Equal(2, host.Audit.Count);
		}
	}

	[Fact]
	public async Task Restricted_Caller_WithNoLiveWorker_ChangesNothing()
	{
		using ConnectorTestHost host = new(authorizer: new FakeWorkflowNameAuthorizer("RestPublished/*"));
		await host.SeedAsync();

		Assert.Equal(HttpStatusCode.NotFound, (await ChangeAsync(host, "block")).Status);
		Assert.Equal(WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
		Assert.Equal("404", Assert.Single(host.Audit)["Status"]);
	}

	[Fact]
	public async Task Unrestricted_Caller_CanBlockAVersionTheLoaderRefuses()
	{
		using ConnectorTestHost host = new();
		await host.SeedAsync(document: "{}");

		Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(host, "block")).Status);
	}

	[Fact]
	public async Task Change_WhilePublishingIsOff_IsLogged()
	{
		using ConnectorTestHost host = new(publishing: false);
		await host.SeedAsync();

		await ChangeAsync(host, "block");

		ConnectorLog entry = Assert.Single(host.Audit);
		Assert.Equal("403", entry["Status"]);
		Assert.Equal("block", entry["Action"]);
	}
}
