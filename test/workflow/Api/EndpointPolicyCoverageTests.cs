// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Endpoints;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Holds the fine-grained authorization model to its one weakness: that it is maintained by hand.
/// </summary>
/// <remarks>
/// <strong>One policy per operation was chosen over a coarse role model, and this is the cost of that choice.</strong>
/// A role model has few enough policies that a missing one is obvious; a per-operation model has as many policies
/// as endpoints, and an endpoint that forgets to name one is simply anonymous. Nothing about that fails — the
/// endpoint answers, the tests pass, and the OpenAPI document even documents it — so the alignment between the
/// policy set and the route surface has to be asserted rather than remembered.
/// <para>
/// Scoped to routes under the configured prefix on purpose. Framework endpoints (the OpenAPI document, the status
/// code handler) are legitimately unauthenticated, and an assertion that swept them in would either fail
/// permanently or need a name-based exclusion list that quietly grows to cover real endpoints.
/// </para>
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed partial class EndpointPolicyCoverageTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryApiEndpoint_NamesAPolicyThisApiDefines()
	{
		// Every opt-in plane enabled, not just the control plane -- this is the test that would have caught an
		// unprotected store, admin or approval route shipping silently, so it has to actually see those routes to catch it.
		using WorkflowApiFactory factory = new(UnsecuredSettingsWithEveryPlane());
		IReadOnlyList<RouteEndpoint> endpoints = ApiEndpoints(factory);

		Assert.NotEmpty(endpoints);

		// A webhook route has no policy: its handler verifies the sender's signature or token, which the marker states.
		Assert.Contains(endpoints, static endpoint => endpoint.Metadata.GetMetadata<WebhookEndpointMarker>() is not null);

		List<string> unprotected = [.. endpoints
			.Where(endpoint => endpoint.Metadata.GetMetadata<WebhookEndpointMarker>() is null
				&& !endpoint.Metadata.OfType<IAuthorizeData>().Any(data => !string.IsNullOrEmpty(data.Policy)))
			.Select(Describe)];

		Assert.True(unprotected.Count == 0, $"Endpoints carrying no authorization policy:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", unprotected)}");

		List<string> unknown = [.. endpoints
			.SelectMany(endpoint => endpoint.Metadata.OfType<IAuthorizeData>()
				.Select(data => data.Policy)
				.Where(policy => !string.IsNullOrEmpty(policy) && !WorkflowApiPolicies.All.Contains(policy, StringComparer.Ordinal))
				.Select(policy => $"{Describe(endpoint)} -> '{policy}'"))];

		// A policy name that is not in the registered set fails closed at runtime, which is the safe direction --
		// but it fails on the first request rather than at startup, and reads as an auth outage rather than a typo.
		Assert.True(unknown.Count == 0, $"Endpoints naming a policy this API does not define:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", unknown)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryApiEndpoint_HasAStableName()
	{
		// WithName values become OpenAPI operationIds, which become method names in three generated clients. An
		// unnamed endpoint gets a generated id that changes with the route, so the generated clients would rename a
		// method on an unrelated edit.
		using WorkflowApiFactory factory = new(UnsecuredSettingsWithEveryPlane());
		IReadOnlyList<RouteEndpoint> endpoints = ApiEndpoints(factory);

		Assert.NotEmpty(endpoints);

		List<string> unnamed = [.. endpoints
			.Where(endpoint => string.IsNullOrEmpty(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName))
			.Select(Describe)];

		Assert.True(unnamed.Count == 0, $"Endpoints with no stable name:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", unnamed)}");

		List<string> names = [.. endpoints.Select(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName)];
		Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheCleanupApply_RequiresTheEntitiesCleanPolicy_AndNothingWeaker()
	{
		// The one route that deletes entities. Its body has to name them, but who may send it is a separate gate, held
		// here by name and, for a secured host, by WorkflowApiSecurityTests.
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		RouteEndpoint apply = Assert.Single(
			ApiEndpoints(factory),
			endpoint => string.Equals(endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName, "ApplyEntityCleanup", StringComparison.Ordinal));

		string policy = Assert.Single(apply.Metadata.OfType<IAuthorizeData>()).Policy!;

		Assert.Equal(WorkflowApiPolicies.ENTITIES_CLEAN, policy);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryRouteWithAnIdOrKeyParameter_CarriesTheRawRouteValuesMarker()
	{
		// An instance id, an entity name or an entity key can hold a slash, which reaches the router as %2F and is left
		// encoded there. Only a marked route has its values read from the raw request target, so a route added without the
		// marker would read the id "a/b" as the literal id "a%2Fb" and no test of the others would notice.
		using WorkflowApiFactory factory = new(UnsecuredSettingsWithEveryPlane());
		List<RouteEndpoint> withIds = [.. ApiEndpoints(factory).Where(static endpoint => endpoint.RoutePattern.Parameters.Any(static parameter => parameter.Name is "instanceId" or "entityName" or "entityKey"))];

		// Routes of each kind, so that a filter which matched nothing could not make the assertion below pass.
		Assert.Contains(withIds, static endpoint => endpoint.RoutePattern.Parameters.Any(static parameter => parameter.Name == "instanceId"));
		Assert.Contains(withIds, static endpoint => endpoint.RoutePattern.Parameters.Any(static parameter => parameter.Name == "entityKey"));
		Assert.Contains(withIds, static endpoint => endpoint.RoutePattern.RawText!.Contains("/store/state/", StringComparison.Ordinal));

		List<string> unmarked = [.. withIds
			.Where(static endpoint => endpoint.Metadata.GetMetadata<RawRouteValuesMarker>() is null)
			.Select(Describe)];

		Assert.True(unmarked.Count == 0, $"Routes with an id or key parameter that do not carry the marker:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", unmarked)}");

		// The policy reads a segment that is one literal or one parameter; a segment of several parts, such as "{id}.json", would
		// be left as the router found it without anyone noticing.
		List<string> complex = [.. ApiEndpoints(factory)
			.Where(static endpoint => endpoint.Metadata.GetMetadata<RawRouteValuesMarker>() is not null && endpoint.RoutePattern.PathSegments.Any(static segment => segment.Parts.Count != 1))
			.Select(Describe)];

		Assert.True(complex.Count == 0, $"Marked routes with a segment of several parts:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", complex)}");
	}

	/// <summary>
	/// Returns the endpoints this API maps, excluding framework-owned ones.
	/// </summary>
	/// <param name="factory">The host to read the endpoint table from.</param>
	/// <returns>Every route endpoint under the API's route prefix.</returns>
	private static IReadOnlyList<RouteEndpoint> ApiEndpoints(WorkflowApiFactory factory)
	{
		EndpointDataSource source = factory.Services.GetRequiredService<EndpointDataSource>();

		return [.. source.Endpoints
			.OfType<RouteEndpoint>()
			// Leading slash trimmed because the raw text keeps whatever spelling the group was mapped with, and a
			// filter that silently matched nothing would make both assertions above pass by having nothing to check.
			.Where(endpoint => endpoint.RoutePattern.RawText?.TrimStart('/').StartsWith("v1/api/", StringComparison.Ordinal) == true)];
	}

	private static string Describe(RouteEndpoint endpoint) => $"{endpoint.DisplayName} [{endpoint.RoutePattern.RawText}]";

	/// <summary>Unsecured settings with the store, admin, approval, schedule, limit and webhook routes also mapped, so both gates above sweep them too.</summary>
	private static Dictionary<string, string?> UnsecuredSettingsWithEveryPlane()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:EnableApprovals"] = "true";
		settings["WorkflowApi:EnableSchedules"] = "true";
		settings["WorkflowApi:EnableLimits"] = "true";
		settings["WorkflowApi:EnableConnectors"] = "true";
		settings["WorkflowApi:EnableConnectorPublishing"] = "true";
		settings["WorkflowApi:Webhooks:ci:TaskHub"] = "default";
		settings["WorkflowApi:Webhooks:ci:Scheme"] = "GitHub";
		settings["WorkflowApi:Webhooks:ci:Secret"] = "secret:env:UNUSED_HOOK_SECRET";
		settings["WorkflowApi:Webhooks:ci:WorkflowName"] = "Order";
		return settings;
	}
}
