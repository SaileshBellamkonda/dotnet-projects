// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>The permissions and switches of every connector route.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectorRouteTests
{
	private const string HUB = "default";

	/// <summary>Every route, by the endpoint it is and whether it only reads.</summary>
	private static readonly (string Name, HttpMethod Method, string Route, bool Reads)[] _routes =
	[
		("list", HttpMethod.Get, "connectors", true),
		("view", HttpMethod.Get, "connectors/crm/versions/1", true),
		("validate", HttpMethod.Post, "connectors/validate", false),
		("import", HttpMethod.Post, "connectors/import?name=crm", false),
		("publish", HttpMethod.Post, "connectors/crm", false),
		("retire", HttpMethod.Post, "connectors/crm/versions/1/retire", false),
		("block", HttpMethod.Post, "connectors/crm/versions/1/block", false),
		("test", HttpMethod.Post, "connectors/crm/versions/1/operations/get/test", false),
	];

	public static TheoryData<string> Routes => [.. _routes.Select(static route => route.Name)];

	public static TheoryData<string> Writes => [.. _routes.Where(static route => !route.Reads).Select(static route => route.Name)];

	private static string? Body(string route) => route switch
	{
		"list" or "view" or "retire" or "block" => null,
		"test" => """{"connection":"crm","arguments":{"id":"1"}}""",
		"import" => """{"openapi":"3.0.3"}""",
		_ => ConnectorTestHost.Document(version: 2),
	};

	private static Task<ConnectorAnswer> SendAsync(ConnectorTestHost host, string name, IReadOnlyList<string>? scopes = null, string? apiKey = null, IReadOnlyList<string>? hubs = null, string hub = HUB)
	{
		(_, HttpMethod method, string route, _) = _routes.Single(candidate => candidate.Name == name);
		return host.SendAsync(method, $"{hub}/{route}", scopes, Body(name), apiKey, hubs);
	}

	private static async Task<ConnectorTestHost> SeededHostAsync(ConnectorTestHost host)
	{
		await host.AddWorkerAsync().ConfigureAwait(false);
		await host.SeedAsync().ConfigureAwait(false);
		return host;
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task Route_WithoutItsPermission_IsForbidden_AndChangesNothing(string name)
	{
		using ConnectorTestHost host = await SeededHostAsync(new ConnectorTestHost());
		bool reads = _routes.Single(route => route.Name == name).Reads;

		// The permission of the other kind of route, and every unrelated one, is not enough.
		string[] others = [.. WorkflowApiPolicies.All.Where(policy => policy != (reads ? WorkflowApiPolicies.CONNECTORS_READ : WorkflowApiPolicies.CONNECTORS_PUBLISH))];

		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, name, [])).Status);
		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, name, others)).Status);
		Assert.Equal(WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
		Assert.Null(await host.StoredAsync(version: 2));
		Assert.Empty(host.Client.Calls);
	}

	[Fact]
	public async Task Test_NeedsTheStartPermissionAsWellAsThePublishPermission()
	{
		using ConnectorTestHost host = await SeededHostAsync(new ConnectorTestHost());

		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, "test", [WorkflowApiPolicies.CONNECTORS_PUBLISH])).Status);
		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, "test", [WorkflowApiPolicies.WORKFLOWS_CREATE])).Status);
		Assert.Empty(host.Client.Calls);
		Assert.Equal(HttpStatusCode.Created, (await SendAsync(host, "test")).Status);
	}

	[Theory]
	[MemberData(nameof(Writes))]
	public async Task Write_WhilePublishingIsOff_IsRefused_AndChangesNothing(string name)
	{
		using ConnectorTestHost host = await SeededHostAsync(new ConnectorTestHost(publishing: false));

		ConnectorAnswer answer = await SendAsync(host, name);

		Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
		Assert.Contains("not enabled", answer.Detail, StringComparison.Ordinal);
		Assert.Equal(WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
		Assert.Null(await host.StoredAsync(version: 2));
		Assert.Empty(host.Client.Calls);
		Assert.Equal(HttpStatusCode.OK, (await SendAsync(host, "list")).Status);
		Assert.Equal(HttpStatusCode.OK, (await SendAsync(host, "view")).Status);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task Route_WhileConnectorsAreOff_IsNotFound_EvenWhenMapped(string name)
	{
		// The sample host maps only when the option is set; a host that maps anyway still serves nothing.
		using ConnectorTestHost host = new(connectors: false);

		Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(host, name)).Status);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task Route_ForAHubTheCallerDoesNotReach_IsRefused(string name)
	{
		using ConnectorTestHost host = await SeededHostAsync(new ConnectorTestHost());

		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, name, hubs: ["other"])).Status);
		Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(host, name, apiKey: ConnectorTestHost.OTHER_HUB_KEY)).Status);
		Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(host, name, hub: "missing")).Status);
		Assert.Empty(host.Client.Calls);
		Assert.Equal(WorkflowConnectorStatus.Active, (await host.StoredAsync())!.Status);
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task Route_AgainstAStoreWithoutTheFacet_SaysSo(string name)
	{
		using ConnectorTestHost host = new(store: new FakeWorkflowStore());
		if (name is "validate" or "import")
		{
			// Neither needs the store's connectors.
			return;
		}

		ConnectorAnswer answer = await SendAsync(host, name);

		Assert.Equal(HttpStatusCode.NotImplemented, answer.Status);
		Assert.Contains("store", answer.Detail, StringComparison.Ordinal);
		Assert.Empty(host.Client.Calls);
	}

	[Theory]
	[InlineData("validate")]
	[InlineData("publish")]
	[InlineData("import")]
	[InlineData("view")]
	public async Task Route_WithoutTheRegisteredValidatorOrImporter_SaysSo(string name)
	{
		using ConnectorTestHost host = await SeededHostAsync(new ConnectorTestHost(registerServices: false));

		ConnectorAnswer answer = await SendAsync(host, name);

		Assert.Equal(HttpStatusCode.NotImplemented, answer.Status);
		Assert.Contains("registers", answer.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ApiKey_WithTheScopes_IsServed_AndWithoutThem_IsForbidden()
	{
		using ConnectorTestHost host = await SeededHostAsync(new ConnectorTestHost());

		Assert.Equal(HttpStatusCode.OK, (await SendAsync(host, "list", apiKey: ConnectorTestHost.READER_KEY)).Status);
		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, "publish", apiKey: ConnectorTestHost.READER_KEY)).Status);
		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, "publish", apiKey: ConnectorTestHost.WORKER_KEY)).Status);
		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, "block", apiKey: ConnectorTestHost.WORKER_KEY)).Status);
		Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(host, "list", apiKey: ConnectorTestHost.WORKER_KEY)).Status);
		Assert.Equal(HttpStatusCode.Created, (await SendAsync(host, "publish", apiKey: ConnectorTestHost.PUBLISHER_KEY)).Status);
	}

	[Fact]
	public async Task Discovery_ReportsTheFeature_AndPublishOnlyWhileItIsEnabled()
	{
		using ConnectorTestHost enabled = new();
		using ConnectorTestHost readOnly = new(publishing: false);
		string[] scopes = [.. ConnectorTestHost.Publisher, WorkflowApiPolicies.DISCOVERY_READ];

		ConnectorAnswer on = await enabled.SendAsync(HttpMethod.Get, $"{HUB}/", scopes);
		ConnectorAnswer off = await readOnly.SendAsync(HttpMethod.Get, $"{HUB}/", scopes);

		Assert.True(on.Json.GetProperty("features").GetProperty("connectors").GetBoolean());
		Assert.True(on.Json.GetProperty("authorized").GetProperty(WorkflowApiPolicies.CONNECTORS_PUBLISH).GetBoolean());
		Assert.True(off.Json.GetProperty("features").GetProperty("connectors").GetBoolean());
		Assert.False(off.Json.GetProperty("authorized").GetProperty(WorkflowApiPolicies.CONNECTORS_PUBLISH).GetBoolean());
		Assert.True(off.Json.GetProperty("authorized").GetProperty(WorkflowApiPolicies.CONNECTORS_READ).GetBoolean());
	}
}
