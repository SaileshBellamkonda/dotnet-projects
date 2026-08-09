// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Proxy;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace GoldBull.Ui.Shell.Server.Forwarding;

/// <summary>
/// Builds the address a forwarded call goes to, and refuses every path that could leave the API's base address.
/// </summary>
internal static class UiForwarderTarget
{
	private const int MAXIMUM_DECODING_PASSES = 4;

	/// <summary>Reads what follows the forwarder's own address in a request, in the form the browser sent it.</summary>
	/// <param name="request">The request.</param>
	/// <param name="prefix">The forwarder's own address below the path base, such as <c>/_api/orders</c>.</param>
	/// <param name="remainder">The rest of the path, still encoded: empty, or beginning with a slash.</param>
	/// <returns><see langword="true"/> when the request is below <paramref name="prefix"/>.</returns>
	/// <remarks>
	/// The server decodes the path before the host sees it, except <c>%2F</c>, so what it holds cannot say whether a browser
	/// sent <c>a%252Fb</c> or <c>a%2Fb</c>, or <c>a%2541b</c> or <c>a%41b</c>, and an id the browser meant literally reaches the
	/// API as another one. The raw request target says it, and is forwarded as it came. A host that sets no raw target, such as
	/// the in-memory test server, gets the decoded path encoded again, which is exact for every id without a <c>%</c> followed
	/// by two hexadecimal digits.
	/// <para>
	/// Behind a proxy that strips the path prefix and sends it in <c>X-Forwarded-Prefix</c>, the path base holds a prefix the raw
	/// target lacks. The host records what the trusted headers supplied (<see cref="UiForwardedPrefix"/>), and the raw target is
	/// accepted with the whole path base or with the path base less that part, and with nothing in between. One proxy hop is
	/// read: a header that names two prefixes records the last, and a raw target that holds the other is not read.
	/// </para>
	/// <para>
	/// A target in absolute form (<c>http://host/path</c>) is read by the path that follows its authority. A <c>#</c> is an
	/// ordinary character of the path, as it is for the server that reads it, and is forwarded as <c>%23</c>: left as it is it
	/// would end the address of the call and cut off what follows. Only a <c>?</c> ends the path.
	/// </para>
	/// </remarks>
	public static bool TryReadRemainder(HttpRequest request, string prefix, out string remainder)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(prefix);

		remainder = string.Empty;
		string rawPath = ReadRawPath(request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget ?? string.Empty);

		if (rawPath.Length == 0)
		{
			if (!request.Path.StartsWithSegments(prefix, out PathString rest))
			{
				return false;
			}

			remainder = rest.ToUriComponent();
			return true;
		}

		string[] raw = rawPath.Split('/');

		// A proxy that keeps the prefix leaves the whole path base in the raw target. One that strips it and says so in
		// X-Forwarded-Prefix leaves out what the header supplied, which the host recorded. Nothing in between is accepted, and a
		// request whose raw target fits neither is not read.
		if (!TryReadAfter(raw, request.PathBase, prefix, out remainder))
		{
			PathString supplied = request.HttpContext.Features.Get<UiForwardedPrefix>()?.Prefix ?? PathString.Empty;

			if (!supplied.HasValue
				|| !request.PathBase.StartsWithSegments(supplied, StringComparison.OrdinalIgnoreCase, out PathString kept)
				|| !TryReadAfter(raw, kept, prefix, out remainder))
			{
				remainder = string.Empty;
				return false;
			}
		}

		return true;
	}

	private static bool TryReadAfter(string[] raw, PathString pathBase, string prefix, out string remainder)
	{
		remainder = string.Empty;
		string[] own = pathBase.Add(new PathString(prefix)).Value!.Split('/');

		if (raw.Length < own.Length)
		{
			return false;
		}

		// The segments that are the path base and the forwarder's own address, found again in the raw path.
		for (int index = 1; index < own.Length; index++)
		{
			if (!string.Equals(Uri.UnescapeDataString(raw[index]), own[index], StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
		}

		// The checks that follow read the escaped text, so a hash that is escaped here still shows the segments after it.
		remainder = raw.Length == own.Length ? string.Empty : "/" + string.Join('/', raw[own.Length..]).Replace("#", "%23", StringComparison.Ordinal);
		return true;
	}

	/// <summary>Reads the path out of a raw request target.</summary>
	/// <param name="target">The raw request target, as the browser wrote it.</param>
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

	/// <summary>Builds the address of a forwarded call.</summary>
	/// <param name="baseAddress">The base address of the API, ending with a slash.</param>
	/// <param name="remainingPath">The path after the forwarder's own part, encoded as <see cref="TryReadRemainder"/> returns it.</param>
	/// <param name="query">The query of the request.</param>
	/// <param name="target">The address.</param>
	/// <returns><see langword="true"/> when the address stays below <paramref name="baseAddress"/>.</returns>
	public static bool TryBuild(Uri baseAddress, string remainingPath, QueryString query, [NotNullWhen(true)] out Uri? target)
	{
		target = null;
		string relative = remainingPath.StartsWith('/') ? remainingPath[1..] : remainingPath;

		if (!relative.Split('/').All(IsSafeSegment))
		{
			return false;
		}

		// Concatenated, not resolved: resolving would let "//host" replace the authority.
		if (!Uri.TryCreate(string.Concat(baseAddress.AbsoluteUri, relative, query.ToUriComponent()), UriKind.Absolute, out Uri? candidate)
			|| !IsBelow(baseAddress, candidate))
		{
			return false;
		}

		target = candidate;
		return true;
	}

	// The API, or something in front of it, may decode a segment once more and then read a dot segment or a separator.
	private static bool IsSafeSegment(string segment)
	{
		string current = segment;

		for (int pass = 0; pass < MAXIMUM_DECODING_PASSES; pass++)
		{
			if (current.Any(char.IsControl) || current.Contains('\\', StringComparison.Ordinal) || current.Split('/').Any(IsDotSegment))
			{
				return false;
			}

			string decoded = Uri.UnescapeDataString(current);

			if (string.Equals(decoded, current, StringComparison.Ordinal))
			{
				return true;
			}

			current = decoded;
		}

		return false;
	}

	// Some servers drop what follows a semicolon before they read a segment, so "..;x" is a dot segment to them.
	private static bool IsDotSegment(string part) => part.Split(';')[0].Trim() is "." or "..";

	private static bool IsBelow(Uri baseAddress, Uri candidate)
		=> Uri.Compare(baseAddress, candidate, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0
			&& candidate.AbsolutePath.StartsWith(baseAddress.AbsolutePath, StringComparison.Ordinal);
}
