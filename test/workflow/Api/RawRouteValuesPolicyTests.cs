// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Endpoints;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.AspNetCore.Routing.Patterns;

namespace GoldBull.Workflow.Api;

/// <summary>
/// What the raw-route-values policy does with a <c>#</c> in the request target it is handed, without a server in front of it.
/// </summary>
/// <remarks>
/// Kestrel refuses a raw <c>#</c> before routing, so no request through it can reach the policy with one. A server that
/// accepts it can, and the policy must then read the <c>#</c> as an ordinary character of the path, never end the path at it
/// and never read the segments after it as another resource. These tests give the policy a crafted request, the target on
/// the request-target feature and the path a server that accepts <c>#</c> would have decoded, and a candidate set.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RawRouteValuesPolicyTests
{
	private const string WORKFLOW_PATTERN = "/v1/api/{taskHub}/workflows/{id}";
	private const string ENTITY_PATTERN = "/v1/api/{taskHub}/entities/{name}/{**key}";

	[Theory]
	[InlineData(WORKFLOW_PATTERN, "/v1/api/default/workflows/a%2Fb#frag", "id", "a/b#frag")]
	[InlineData(WORKFLOW_PATTERN, "/v1/api/default/workflows/a#b%2Fc", "id", "a#b/c")]
	[InlineData(WORKFLOW_PATTERN, "/v1/api/default/workflows/a#frag", "id", "a#frag")]
	[InlineData(ENTITY_PATTERN, "/v1/api/default/entities/counter/a#b%2Fc", "key", "a#b/c")]
	[InlineData(ENTITY_PATTERN, "/v1/api/default/entities/counter/a#b/c%2Fd", "key", "a#b/c/d")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHashInTheRawPath_IsPartOfTheValue(string pattern, string target, string name, string expected)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(target);

		(CandidateSet candidates, HttpContext context) = Arrange(pattern, target, target, found: ValuesRead(pattern, target));

		await new RawRouteValuesPolicy().ApplyAsync(context, candidates).ConfigureAwait(true);

		Assert.True(candidates.IsValidCandidate(0));
		Assert.Equal(expected, candidates[0].Values![name]);
	}

	[Theory]
	[InlineData(WORKFLOW_PATTERN, "/v1/api/default/workflows/a%2Fb#/../x", "/v1/api/default/workflows/x")]
	[InlineData(WORKFLOW_PATTERN, "/v1/api/default/workflows/a%2Fb#frag/../../x", "/v1/api/default/x")]
	[InlineData(ENTITY_PATTERN, "/v1/api/default/entities/counter/a%2Fb#/../../x", "/v1/api/default/entities/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADotSegmentAfterAHash_IsRefused_AndNeverReadAsAnotherResource(string pattern, string target, string normalizedPath)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(normalizedPath);

		// The server removed the dot segments and the segments they cancel, so what the router saw is another path than the target.
		(CandidateSet candidates, HttpContext context) = Arrange(pattern, target, normalizedPath, found: ValuesRead(pattern, normalizedPath));

		await new RawRouteValuesPolicy().ApplyAsync(context, candidates).ConfigureAwait(true);

		Assert.False(candidates.IsValidCandidate(0));
	}

	[Theory]
	[InlineData("/api", WORKFLOW_PATTERN, "/api/v1/api/default/workflows/a%2Fb", "/v1/api/default/workflows/a%2Fb", "id", "a/b")]
	[InlineData("/api", WORKFLOW_PATTERN, "/v1/api/default/workflows/a%2Fb", "/v1/api/default/workflows/a%2Fb", "id", "a/b")]
	[InlineData("/api", WORKFLOW_PATTERN, "/API/v1/api/default/workflows/a%2Fb", "/v1/api/default/workflows/a%2Fb", "id", "a/b")]
	[InlineData("/api", WORKFLOW_PATTERN, "/%61pi/v1/api/default/workflows/a%2Fb%252Fc", "/v1/api/default/workflows/a%2Fb%252Fc", "id", "a/b%2Fc")]
	[InlineData("/a/b", WORKFLOW_PATTERN, "/a/b/v1/api/default/workflows/x%2Fy", "/v1/api/default/workflows/x%2Fy", "id", "x/y")]
	[InlineData("/a/b", WORKFLOW_PATTERN, "/v1/api/default/workflows/x%2Fy", "/v1/api/default/workflows/x%2Fy", "id", "x/y")]
	[InlineData("/api", ENTITY_PATTERN, "/api/v1/api/default/entities/counter/a%2Fb/c", "/v1/api/default/entities/counter/a%2Fb/c", "key", "a/b/c")]
	[InlineData("/api", ENTITY_PATTERN, "/v1/api/default/entities/counter/a%2Fb/c", "/v1/api/default/entities/counter/a%2Fb/c", "key", "a/b/c")]
	[InlineData("", WORKFLOW_PATTERN, "/v1/api/default/workflows/a%2Fb", "/v1/api/default/workflows/a%2Fb", "id", "a/b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThePathBaseInTheRawTarget_IsAllOfItOrNoneOfIt(string pathBase, string pattern, string target, string path, string name, string expected)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(path);

		(CandidateSet candidates, HttpContext context) = Arrange(pattern, target, path, found: ValuesRead(pattern, path), pathBase);

		await new RawRouteValuesPolicy().ApplyAsync(context, candidates).ConfigureAwait(true);

		Assert.True(candidates.IsValidCandidate(0));
		Assert.Equal(expected, candidates[0].Values![name]);
	}

	[Theory]
	[InlineData("/api", "/other/v1/api/default/workflows/a%2Fb")]
	[InlineData("/api", "/apix/v1/api/default/workflows/a%2Fb")]
	[InlineData("/api", "/api/api/v1/api/default/workflows/a%2Fb")]
	[InlineData("/a/b", "/b/v1/api/default/workflows/a%2Fb")]
	[InlineData("/a/b", "/a/v1/api/default/workflows/a%2Fb")]
	[InlineData("/a/b", "/x/y/v1/api/default/workflows/a%2Fb")]
	[InlineData("/a/b", "/b/a/v1/api/default/workflows/a%2Fb")]
	[InlineData("/api", "/v1/api/default/other/a%2Fb")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARawTargetThatHoldsAnotherPrefixOrATailOfThePathBase_IsRefused(string pathBase, string target)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		ArgumentNullException.ThrowIfNull(target);

		const string Path = "/v1/api/default/workflows/a%2Fb";
		(CandidateSet candidates, HttpContext context) = Arrange(WORKFLOW_PATTERN, target, Path, found: ValuesRead(WORKFLOW_PATTERN, Path), pathBase);

		await new RawRouteValuesPolicy().ApplyAsync(context, candidates).ConfigureAwait(true);

		Assert.False(candidates.IsValidCandidate(0));
	}

	private static (CandidateSet Candidates, HttpContext Context) Arrange(string pattern, string rawTarget, string path, RouteValueDictionary found, string pathBase = "")
	{
		DefaultHttpContext context = new();
		context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget = rawTarget;
		context.Request.PathBase = new PathString(pathBase.Length == 0 ? null : pathBase);
		context.Request.Path = new PathString(path);

		RouteEndpoint endpoint = new(
			static _ => Task.CompletedTask,
			RoutePatternFactory.Parse(pattern),
			order: 0,
			new EndpointMetadataCollection(RawRouteValuesMarker.Instance),
			displayName: pattern);

		return (new CandidateSet([endpoint], [found], [0]), context);
	}

	// What the router copies out of the path it was given: each parameter's text as it stands in the path, the catch-all the rest.
	private static RouteValueDictionary ValuesRead(string pattern, string path)
	{
		string[] segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		RouteValueDictionary values = [];
		RoutePatternPathSegment[] patternSegments = [.. RoutePatternFactory.Parse(pattern).PathSegments];

		for (int index = 0; index < patternSegments.Length && index < segments.Length; index++)
		{
			if (patternSegments[index].Parts[0] is RoutePatternParameterPart parameter)
			{
				values[parameter.Name] = parameter.IsCatchAll ? string.Join('/', segments[index..]) : segments[index];
			}
		}

		return values;
	}
}
