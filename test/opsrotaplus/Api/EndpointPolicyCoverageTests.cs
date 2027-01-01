// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Every route of the API names a policy, except the acknowledge link: a route without one would answer anyone, and
/// nothing else would fail. The expectation is the access rule of the API, so a new route has to be listed here or carry
/// a policy.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointPolicyCoverageTests
{
	private static readonly string[] _anonymousRoutes =
	[
		"GET /opsrotaplus/v1/ack/{token}",
		"POST /opsrotaplus/v1/ack/{token}",
		"GET /opsrotaplus/v1/calendar/{token}.ics"
	];

	[Fact]
	public async Task EveryApiRoute_NamesAPolicyExceptTheLinksWithASecret()
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(true);
		IReadOnlyList<RouteEndpoint> endpoints = host.Endpoints();

		Assert.NotEmpty(endpoints);
		Assert.Equal(_anonymousRoutes.Order(StringComparer.Ordinal), Unprotected(endpoints).Order(StringComparer.Ordinal));

		// An anonymous route says so, so that a host's fallback policy does not take it away by accident.
		Assert.All(
			endpoints.Where(endpoint => _anonymousRoutes.Contains(Describe(endpoint))),
			static endpoint => Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>()));

		Assert.DoesNotContain(
			endpoints.SelectMany(static endpoint => endpoint.Metadata.OfType<IAuthorizeData>()).Select(static data => data.Policy),
			static policy => !string.IsNullOrEmpty(policy) && !OpsRotaPlusApiPolicyNames.All.Contains(policy));
	}

	[Fact]
	public async Task EveryApiRoute_HasAStableUniqueName()
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(true);

		List<string?> names = [.. host.Endpoints().Select(static endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName)];

		Assert.DoesNotContain(null, names);
		Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
	}

	[Fact]
	public async Task ARouteWithoutAPolicy_IsFound()
	{
		using ApiHost host = await ApiHost.StartAsync(configureApp: static app => app.MapGet("/opsrotaplus/v1/stub", static () => Results.Ok())).ConfigureAwait(true);

		Assert.Contains("GET /opsrotaplus/v1/stub", Unprotected(host.Endpoints()));
	}

	private static List<string> Unprotected(IEnumerable<RouteEndpoint> endpoints)
		=> [.. endpoints
			.Where(static endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
				|| !endpoint.Metadata.OfType<IAuthorizeData>().Any(static data => !string.IsNullOrEmpty(data.Policy)))
			.Select(Describe)];

	private static string Describe(RouteEndpoint endpoint)
		=> $"{endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods[0]} {endpoint.RoutePattern.RawText}";
}
