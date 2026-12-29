// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the store and admin planes are refused to a caller restricted to some names, that discovery does not offer
/// them or the entity call to it, and that no route of either plane is ever declared as enforcing the names itself.
/// </summary>
/// <remarks>
/// The routes of each plane are read from the mapped endpoints, so a route added later is covered without a new test.
/// A restricted caller holds every scope in these tests, so the only thing that can refuse it is the name gate.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNamePlaneTests
{
	private static readonly string[] _callerPatterns = ["Orders*"];

	private static FakeWorkerRegistryWorkflowStore RegistryStore()
		=> new();

	private static List<RouteEndpoint> PlaneRoutes(WorkflowNameTestHost host)
		=> [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints
			.OfType<RouteEndpoint>()
			.Where(static endpoint => endpoint.Metadata.GetMetadata<ITagsMetadata>()?.Tags.Any(static tag => tag is "WorkflowStore" or "WorkflowAdmin") == true)];

	private static string Concrete(RouteEndpoint endpoint)
	{
		string raw = endpoint.RoutePattern.RawText!.TrimStart('/');
		raw = raw["v1/api/".Length..];
		return System.Text.RegularExpressions.Regex.Replace(raw, @"\{\*?(?<n>\w+)(:[^}]*)?\}", static match => match.Groups["n"].Value switch
		{
			"taskHub" => "default",
			"keyId" => "11111111-2222-3333-4444-555555555555",
			"version" => "1",
			_ => "x1",
		});
	}

	private static async Task<JsonElement> DiscoveryAsync(WorkflowNameTestHost host, bool useKey = false)
	{
		using HttpResponseMessage response = await host.SendAsync(HttpMethod.Get, "default", [.. WorkflowApiPolicies.All], useStoreKey: useKey).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)).RootElement.Clone();
	}

	[Fact]
	public async Task RestrictedCaller_Discovery_ReportsStoreAndAdminAsNotAuthorized_AndTheEntityCallAsOff()
	{
		using WorkflowNameTestHost host = new(RegistryStore(), new FakeWorkflowNameAuthorizer(_callerPatterns), mapPlanes: true);

		JsonElement document = await DiscoveryAsync(host).ConfigureAwait(true);
		JsonElement authorized = document.GetProperty("authorized");

		Assert.True(authorized.TryGetProperty(WorkflowApiPolicies.STORE, out JsonElement store) && !store.GetBoolean());
		Assert.True(authorized.TryGetProperty(WorkflowApiPolicies.ADMIN, out JsonElement admin) && !admin.GetBoolean());
		Assert.False(document.GetProperty("features").GetProperty(GoldBull.Workflow.Api.Contracts.WorkflowApiFeatures.ENTITY_CALL).GetBoolean());
	}

	[Fact]
	public async Task RestrictedApiKey_Discovery_ReportsStoreAsNotAuthorized()
	{
		using WorkflowNameTestHost host = new(RegistryStore(), authorizer: null, mapPlanes: true, storeKeyNames: _callerPatterns);

		JsonElement authorized = (await DiscoveryAsync(host, useKey: true).ConfigureAwait(true)).GetProperty("authorized");

		Assert.False(authorized.GetProperty(WorkflowApiPolicies.STORE).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.WORKFLOWS_LIST).GetBoolean());
	}

	[Fact]
	public async Task UnrestrictedApiKey_Discovery_StillReportsStoreAsAuthorized()
	{
		using WorkflowNameTestHost host = new(RegistryStore(), authorizer: null, mapPlanes: true);

		JsonElement authorized = (await DiscoveryAsync(host, useKey: true).ConfigureAwait(true)).GetProperty("authorized");

		Assert.True(authorized.GetProperty(WorkflowApiPolicies.STORE).GetBoolean());
	}

	[Fact]
	public async Task RestrictedCaller_Discovery_KeepsTheEntitySignalAndWorkflowCreatePoliciesReported()
	{
		using WorkflowNameTestHost host = new(RegistryStore(), new FakeWorkflowNameAuthorizer(_callerPatterns), mapPlanes: true);

		using HttpResponseMessage response = await host.GetAsync(
			"default",
			[WorkflowApiPolicies.DISCOVERY_READ, WorkflowApiPolicies.ENTITIES_SIGNAL, WorkflowApiPolicies.WORKFLOWS_CREATE]).ConfigureAwait(true);
		JsonElement authorized = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)).RootElement.GetProperty("authorized");

		Assert.True(authorized.GetProperty(WorkflowApiPolicies.ENTITIES_SIGNAL).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.WORKFLOWS_CREATE).GetBoolean());
	}

	[Fact]
	public async Task RestrictedCaller_WithEveryScope_Discovery_ReportsStoreAndAdminAsNotAuthorized()
	{
		using WorkflowNameTestHost host = new(RegistryStore(), new FakeWorkflowNameAuthorizer(), mapPlanes: true);

		JsonElement authorized = (await DiscoveryAsync(host).ConfigureAwait(true)).GetProperty("authorized");

		Assert.False(authorized.GetProperty(WorkflowApiPolicies.STORE).GetBoolean());
		Assert.False(authorized.GetProperty(WorkflowApiPolicies.ADMIN).GetBoolean());
		Assert.True(authorized.GetProperty(WorkflowApiPolicies.WORKFLOWS_LIST).GetBoolean());
	}

	[Fact]
	public async Task UnrestrictedCaller_Discovery_IsUnchanged_AndOffersTheEntityCall()
	{
		using WorkflowNameTestHost without = new(RegistryStore(), authorizer: null, mapPlanes: true);
		using WorkflowNameTestHost star = new(RegistryStore(), new FakeWorkflowNameAuthorizer("*"), mapPlanes: true);

		using HttpResponseMessage expected = await without.SendAsync(HttpMethod.Get, "default", [.. WorkflowApiPolicies.All]).ConfigureAwait(true);
		using HttpResponseMessage actual = await star.SendAsync(HttpMethod.Get, "default", [.. WorkflowApiPolicies.All]).ConfigureAwait(true);
		string expectedBody = await expected.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		string actualBody = await actual.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expectedBody, actualBody);
		JsonElement document = JsonDocument.Parse(actualBody).RootElement;
		Assert.True(document.GetProperty("features").GetProperty(GoldBull.Workflow.Api.Contracts.WorkflowApiFeatures.ENTITY_CALL).GetBoolean());
		Assert.True(document.GetProperty("authorized").GetProperty(WorkflowApiPolicies.ADMIN).GetBoolean());
	}

	[Fact]
	public void NoRouteOfTheStoreOrAdminPlane_IsDeclaredAsEnforcingTheNames()
	{
		using WorkflowNameTestHost host = new(RegistryStore(), new FakeWorkflowNameAuthorizer(_callerPatterns), mapPlanes: true);

		List<RouteEndpoint> routes = PlaneRoutes(host);

		Assert.Contains(routes, static route => route.RoutePattern.RawText!.Contains("/store/", StringComparison.Ordinal));
		Assert.Contains(routes, static route => route.RoutePattern.RawText!.Contains("/admin/", StringComparison.Ordinal));
		Assert.Contains(routes, static route => route.RoutePattern.RawText!.Contains("/store/changes", StringComparison.Ordinal));
		List<string> declared = [.. routes
			.Where(static route => route.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>() is not null)
			.Select(static route => $"{route.DisplayName} [{route.RoutePattern.RawText}]")];
		Assert.True(declared.Count == 0, $"Plane routes declared with a name treatment:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", declared)}");
		Assert.All(routes, static route => Assert.NotNull(route.Metadata.GetMetadata<WorkflowNameGateMarker>()));
	}

	[Fact]
	public async Task RestrictedCaller_EveryStoreAndAdminRoute_Is403_AndNothingBehindItIsCalled()
	{
		RecordingWorkflowStore store = new();
		FakeWorkflowClient client = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns), client: client, mapPlanes: true, storeKeyNames: _callerPatterns);
		List<RouteEndpoint> routes = PlaneRoutes(host);
		Assert.NotEmpty(routes);

		List<string> wrong = [];
		foreach (RouteEndpoint route in routes)
		{
			foreach (string verb in route.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
			{
				bool storePlane = route.Metadata.GetMetadata<ITagsMetadata>()!.Tags.Contains("WorkflowStore");
				using HttpResponseMessage response = await host.SendAsync(new HttpMethod(verb), Concrete(route), [.. WorkflowApiPolicies.All], useStoreKey: storePlane).ConfigureAwait(true);
				// A body that does not bind is answered 400 before the gate runs, so no handler is reached either way.
				bool bindingRefusal = response.StatusCode == HttpStatusCode.BadRequest && verb is "POST" or "PUT";
				if (response.StatusCode != HttpStatusCode.Forbidden && !bindingRefusal)
				{
					wrong.Add($"{verb} {route.RoutePattern.RawText} -> {(int)response.StatusCode}");
				}
			}
		}

		Assert.True(wrong.Count == 0, $"Not refused with 403:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", wrong)}");
		Assert.Empty(client.Calls);
		Assert.Empty(store.Calls);
		Assert.Equal(0, store.StateReads);
		Assert.Equal(0, store.PurgeCount);
		Assert.Equal(0, store.ApplyEntityCleanupCalls);
		Assert.Null(store.LastEntityInstanceId);
		Assert.Null(store.LastEntityQuery);
		Assert.Null(store.LastCleanupRequest);
		Assert.Null(store.LastPurgeFilter);
	}

	[Fact]
	public async Task RestrictedCaller_WithAnEmptyList_ChangesStream_AndNonGetMethods_AreRefused()
	{
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), mapPlanes: true, storeKeyNames: _callerPatterns);

		foreach ((HttpMethod method, string route, bool key) in new (HttpMethod, string, bool)[]
		{
			(HttpMethod.Get, "default/store/changes", true),
			(HttpMethod.Post, "default/store/state/x1", true),
			(HttpMethod.Put, "default/store/state/x1", true),
			(HttpMethod.Put, "default/admin/keys/11111111-2222-3333-4444-555555555555", false),
			(HttpMethod.Delete, "default/admin/keys/11111111-2222-3333-4444-555555555555", false),
		})
		{
			using HttpResponseMessage response = await host.SendAsync(method, route, [.. WorkflowApiPolicies.All], useStoreKey: key).ConfigureAwait(true);
			Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
			Assert.NotEqual(HttpStatusCode.Accepted, response.StatusCode);
			Assert.NotEqual(HttpStatusCode.NoContent, response.StatusCode);
			Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
		}
	}

	[Fact]
	public async Task UnrestrictedCaller_StoreAndAdminRoutes_AreNotRefusedByTheGate()
	{
		using WorkflowNameTestHost host = new(new FakeWorkflowStore(), new FakeWorkflowNameAuthorizer("*"), mapPlanes: true);

		using HttpResponseMessage state = await host.SendAsync(HttpMethod.Get, "default/store/state/some-instance", [WorkflowApiPolicies.STORE]).ConfigureAwait(true);
		using HttpResponseMessage keys = await host.SendAsync(HttpMethod.Get, "default/admin/keys", [WorkflowApiPolicies.ADMIN]).ConfigureAwait(true);

		Assert.NotEqual(HttpStatusCode.Forbidden, state.StatusCode);
		Assert.NotEqual(HttpStatusCode.Forbidden, keys.StatusCode);
	}
}
