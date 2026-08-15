// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.AspNetCore.Routing.Patterns;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Gives the route values of the API's routes exactly what the client sent: an encoded slash in an id or a key is a slash.
/// </summary>
/// <remarks>
/// <para>
/// Kestrel decodes the request path before routing, except <c>%2F</c>, which it keeps encoded, and the router copies
/// route values out of that path without decoding them again. An id <c>a/b</c> (sent as <c>a%2Fb</c>) and the literal
/// id <c>a%2Fb</c> (sent as <c>a%252Fb</c>) therefore reach a handler as the same text, <c>a%2Fb</c>, and no later step
/// can tell them apart. Only the raw request target can.
/// </para>
/// <para>
/// For a request whose raw path holds an encoded slash this policy sets every route value of a marked route to the raw
/// path segment decoded once with <see cref="Uri.UnescapeDataString(string)"/>, so <c>%2F</c> gives <c>/</c> and
/// <c>%25</c> gives <c>%</c>, and no value is decoded twice. A catch-all value is its raw segments, each decoded, joined
/// with <c>/</c>, so <c>a/b</c> and <c>a%2Fb</c> are the same key there. <see cref="HttpRequest.Path"/> is never a source.
/// </para>
/// <para>
/// A request without an encoded slash, or without a raw target (the in-memory test server sets none), keeps the values
/// the router found: they are exact. A request whose raw segments cannot be matched to the segments the router saw,
/// as when Kestrel removed a dot segment from the path, is refused (404): falling back to the router's value is the
/// collision this policy removes.
/// </para>
/// <para>
/// Behind a proxy that strips the path base this host set, the raw target lacks it. It is read when it holds the whole path
/// base or none of it, and refused when it holds another prefix or part of the path base.
/// </para>
/// <para>
/// A target in absolute form (<c>http://host/path</c>) is read by the path that follows its authority. Kestrel decodes
/// <c>%2F</c> itself for that form, so a path that holds one does not line up with what the router saw and is refused
/// like any other that cannot be matched. A <c>#</c> is an ordinary character of the path, as it is for the router; only
/// a <c>?</c> ends the path.
/// </para>
/// </remarks>
internal sealed class RawRouteValuesPolicy : MatcherPolicy, IEndpointSelectorPolicy
{
	private const string ENCODED_SLASH = "%2F";

	/// <inheritdoc />
	public override int Order => 0;

	/// <inheritdoc />
	public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);

		return endpoints.Any(static endpoint => endpoint.Metadata.GetMetadata<RawRouteValuesMarker>() is not null);
	}

	/// <inheritdoc />
	public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
	{
		ArgumentNullException.ThrowIfNull(httpContext);
		ArgumentNullException.ThrowIfNull(candidates);

		string rawPath = ReadRawPath(httpContext.Features.Get<IHttpRequestFeature>()?.RawTarget ?? string.Empty);

		// No raw path to read, or nothing encoded in it that the router left alone: its values are already exact.
		if (rawPath.Length == 0 || !rawPath.Contains(ENCODED_SLASH, StringComparison.OrdinalIgnoreCase))
		{
			return Task.CompletedTask;
		}

		string[] raw = rawPath.Split('/');
		int skip = CountLeadingPathBase(raw, httpContext.Request.PathBase, httpContext.Request.Path);

		for (int index = 0; index < candidates.Count; index++)
		{
			if (!candidates.IsValidCandidate(index)
				|| candidates[index].Endpoint is not RouteEndpoint endpoint
				|| endpoint.Metadata.GetMetadata<RawRouteValuesMarker>() is null)
			{
				continue;
			}

			RouteValueDictionary? values = skip > 0 && candidates[index].Values is { } found
				? Rewrite(endpoint.RoutePattern, found, raw, skip)
				: null;

			if (values is null)
			{
				candidates.SetValidity(index, false);
				continue;
			}

			candidates.ReplaceEndpoint(index, endpoint, values);
		}

		return Task.CompletedTask;
	}

	/// <summary>Tells how many leading elements of the raw path belong to the path base.</summary>
	/// <param name="raw">The raw path split at <c>/</c>, its first element the empty text before the leading slash.</param>
	/// <param name="pathBase">The path base of the request.</param>
	/// <param name="path">The path the router saw, below the path base.</param>
	/// <returns>
	/// The number of leading elements, the empty one included, that are the path base; 1 when the raw path holds none of it
	/// (a proxy in front of this host stripped it); 0 when the raw path fits neither form.
	/// </returns>
	/// <remarks>
	/// The raw path holds all of the path base, each segment equal to the path base's after one unescape and ignoring case, or
	/// none of it. Nothing in between is admitted, nor another prefix of the same length: this host applies no forwarded
	/// headers, so its path base is one configured value.
	/// </remarks>
	private static int CountLeadingPathBase(string[] raw, PathString pathBase, PathString path)
	{
		string[] seenPath = path.Value?.Split('/') ?? [];

		if (!pathBase.HasValue)
		{
			return raw.Length == seenPath.Length ? 1 : 0;
		}

		string[] seenBase = pathBase.Value!.Split('/');

		if (raw.Length == seenBase.Length + seenPath.Length - 1)
		{
			for (int index = 1; index < seenBase.Length; index++)
			{
				if (!string.Equals(Uri.UnescapeDataString(raw[index]), seenBase[index], StringComparison.OrdinalIgnoreCase))
				{
					return 0;
				}
			}

			return seenBase.Length;
		}

		return raw.Length == seenPath.Length ? 1 : 0;
	}

	/// <summary>Reads the path out of a raw request target.</summary>
	/// <param name="target">The raw request target, as the client wrote it.</param>
	/// <returns>
	/// The path, beginning with a slash: the target up to its <c>?</c>, or for a target in absolute form what follows its
	/// authority (<c>/</c> when nothing does). Empty for a target with no path to read, such as an empty one, <c>*</c> or an
	/// authority.
	/// </returns>
	private static string ReadRawPath(string target)
	{
		int query = target.IndexOf('?', StringComparison.Ordinal);
		string path = query < 0 ? target : target[..query];

		if (path.StartsWith('/'))
		{
			return path;
		}

		int scheme = path.IndexOf("://", StringComparison.Ordinal);
		if (scheme <= 0 || !Uri.CheckSchemeName(path[..scheme]))
		{
			return string.Empty;
		}

		int slash = path.IndexOf('/', scheme + 3);
		return slash < 0 ? "/" : path[slash..];
	}

	/// <summary>Builds the route values of a matched route from the raw segments of the request target.</summary>
	/// <param name="pattern">The route's pattern.</param>
	/// <param name="found">The values the router found.</param>
	/// <param name="raw">The raw path split at <c>/</c>, its first element the empty text before the leading slash.</param>
	/// <param name="skip">The number of leading elements of <paramref name="raw"/> that belong to the path base.</param>
	/// <returns>A copy of <paramref name="found"/> with the decoded values, or <see langword="null"/> when the raw segments do not fit the pattern.</returns>
	private static RouteValueDictionary? Rewrite(RoutePattern pattern, RouteValueDictionary found, string[] raw, int skip)
	{
		RouteValueDictionary values = new(found);

		for (int position = 0; position < pattern.PathSegments.Count; position++)
		{
			RoutePatternPathSegment segment = pattern.PathSegments[position];
			int index = skip + position;
			string piece = index < raw.Length ? raw[index] : string.Empty;

			// A segment of several parts has no route here, and a test of the endpoint table keeps it so.
			switch (segment.Parts.Count == 1 ? segment.Parts[0] : null)
			{
				// What the router matched, found again at the same place in the raw path: the two paths line up.
				case RoutePatternLiteralPart literal when !string.Equals(Uri.UnescapeDataString(piece), literal.Content, StringComparison.OrdinalIgnoreCase):
					return null;

				case RoutePatternParameterPart parameter when values.ContainsKey(parameter.Name):
					values[parameter.Name] = parameter.IsCatchAll
						? string.Join('/', raw.Skip(index).Select(static part => Uri.UnescapeDataString(part)))
						: Uri.UnescapeDataString(piece);
					break;
			}
		}

		return values;
	}
}
