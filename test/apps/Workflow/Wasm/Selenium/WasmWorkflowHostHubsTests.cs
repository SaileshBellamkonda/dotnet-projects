// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// What the hosts of the browser tests give a case that needs several hubs, or a user who is restricted: they start, serve
/// what they promise and give the process-wide variables back, in the WebAssembly render mode. No browser is needed.
/// </summary>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WasmWorkflowHostHubsTests
{
	[Fact]
	public async Task AHostWithAnExtraHub_ListsBothHubs_AndEachHubAnswersFromItsOwnStore()
	{
		FakeWorkflowStore defaultStore = new() { SnapshotsById = Snapshots("only-in-default", "Default order") };
		FakeWorkflowStore otherStore = new() { SnapshotsById = Snapshots("only-in-other", "Other order") };
		using WasmWorkflowHost host = WasmWorkflowHost.Start(
			defaultStore,
			new FakeWorkflowClient(),
			extraHubs: [new WorkflowApiExtraHub("other", otherStore, new FakeWorkflowClient())]);
		using HttpClient http = new() { BaseAddress = host.ApiBaseAddress };
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		ApiResponse<HubListResponse> hubs = await client.ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowInstanceResponse> inDefault = await client.GetWorkflowAsync("default", "only-in-default", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowInstanceResponse> inOther = await client.GetWorkflowAsync("other", "only-in-other", TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiResponse<WorkflowInstanceResponse> crossed = await client.GetWorkflowAsync("other", "only-in-default", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["default", "other"], hubs.Content!.Hubs.Select(static hub => hub.Name));
		Assert.Equal("Default order", inDefault.Content!.Name);
		Assert.Equal("Other order", inOther.Content!.Name);
		Assert.Equal(HttpStatusCode.NotFound, crossed.StatusCode);
	}

	[Fact]
	public async Task AHostWithoutExtraHubs_ListsOnlyTheDefaultHub()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient());
		using HttpClient http = new() { BaseAddress = host.ApiBaseAddress };

		ApiResponse<HubListResponse> hubs = await WorkflowApiClientFactory.Create(http).ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["default"], hubs.Content!.Hubs.Select(static hub => hub.Name));
	}

	[Fact]
	public async Task TheSignInHost_ServesItsIdentityProvider_AndGivesTheVariablesBackWhenDisposed()
	{
		string? modeBefore = Environment.GetEnvironmentVariable("Authentication__Mode");
		string? renderBefore = Environment.GetEnvironmentVariable("Ui__RenderMode");
		string? authorityBefore = Environment.GetEnvironmentVariable("Authentication__Oidc__Authority");
		Uri authority;
		WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient(), extraHubs: null, hubClaim: null);

		try
		{
			authority = host.Authority;
			Assert.Equal("Oidc", Environment.GetEnvironmentVariable("Authentication__Mode"));
			Assert.Equal("WebAssembly", Environment.GetEnvironmentVariable("Ui__RenderMode"));
			Assert.Equal("https", host.BaseAddress.Scheme);

			using HttpClient http = new() { BaseAddress = authority };
			using HttpResponseMessage discovery = await http.GetAsync(new Uri("/.well-known/openid-configuration", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, discovery.StatusCode);
			using JsonDocument document = JsonDocument.Parse(await discovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			Assert.Equal("https://local-test-idp", document.RootElement.GetProperty("issuer").GetString());
		}
		finally
		{
			await host.DisposeAsync().ConfigureAwait(true);
		}

		Assert.Equal(modeBefore, Environment.GetEnvironmentVariable("Authentication__Mode"));
		Assert.Equal(renderBefore, Environment.GetEnvironmentVariable("Ui__RenderMode"));
		Assert.Equal(authorityBefore, Environment.GetEnvironmentVariable("Authentication__Oidc__Authority"));
		Assert.Null(Environment.GetEnvironmentVariable("WorkflowApi__Authentication__Authority"));
	}

	[Theory]
	[InlineData(null, "default,other")]
	[InlineData("other", "other")]
	[InlineData("default other", "default,other")]
	[InlineData("elsewhere", "")]
	public async Task TheSignInHost_GivesAUserOnlyTheHubsOfTheClaim(string? hubClaim, string expected)
	{
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(
			new FakeWorkflowStore(),
			new FakeWorkflowClient(),
			[new WorkflowApiExtraHub("other", new FakeWorkflowStore(), new FakeWorkflowClient())],
			hubClaim);

		// A token as the provider of the host issues it after a refresh too: the claim has to stay.
		string token = await host.IssueTokenAsync(refresh: true, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpClient http = new() { BaseAddress = host.ApiBaseAddress };
		http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

		ApiResponse<HubListResponse> hubs = await WorkflowApiClientFactory.Create(http).ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(hubs.IsSuccessStatusCode, (hubs.Error as ApiException)?.Content);
		Assert.Equal(expected, string.Join(',', hubs.Content!.Hubs.Select(static hub => hub.Name)));
	}

	[Fact]
	public async Task TheSignInHost_WithoutTheHubListScope_LeavesTheListForbidden()
	{
		await using WasmWorkflowOidcHost host = WasmWorkflowOidcHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient(), extraHubs: null, hubClaim: null, scope: "openid profile workflow.discovery.read");

		string token = await host.IssueTokenAsync(refresh: false, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpClient http = new() { BaseAddress = host.ApiBaseAddress };
		http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

		ApiResponse<HubListResponse> hubs = await WorkflowApiClientFactory.Create(http).ListHubsAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, hubs.StatusCode);
	}

	private static Dictionary<string, WorkflowSnapshot> Snapshots(string instanceId, string name) => new(StringComparer.Ordinal)
	{
		[instanceId] = new WorkflowSnapshot
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-1" },
			Name = name,
			Status = WorkflowStatus.Running,
			CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 6, DateTimeKind.Utc),
		},
	};
}
