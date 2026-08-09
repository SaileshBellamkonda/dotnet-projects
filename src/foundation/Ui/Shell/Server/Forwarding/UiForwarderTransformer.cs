// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using Microsoft.AspNetCore.Http;

using Yarp.ReverseProxy.Forwarder;

namespace GoldBull.Ui.Shell.Server.Forwarding;

/// <summary>
/// What leaves the host and what comes back: of the browser's request headers only the listed ones go to the API, none
/// that could speak for someone else, and nothing the API says about cookies, origins or where to go reaches the browser.
/// </summary>
/// <param name="target">The address of the call.</param>
/// <param name="credential">The user's credential, or <see langword="null"/> when the call carries none.</param>
/// <param name="additionalRequestHeaders">The request headers the host passes on besides the ones every call needs.</param>
internal sealed class UiForwarderTransformer(Uri target, ApiCredential? credential, ICollection<string> additionalRequestHeaders) : HttpTransformer
{
	// What an API call needs. Everything else stays behind, so that a header some server trusts cannot be set by a script.
	private static readonly FrozenSet<string> _forwardedRequestHeaders = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		// What the body is.
		"Content-Type",
		"Content-Length",
		"Content-Encoding",
		"Content-Language",
		// What the caller can read.
		"Accept",
		"Accept-Encoding",
		"Accept-Language",
		// Conditions, parts and caching.
		"If-Match",
		"If-None-Match",
		"If-Modified-Since",
		"If-Unmodified-Since",
		"If-Range",
		"Range",
		"Cache-Control",
		"Pragma",
		// Where a stream of events resumes.
		"Last-Event-ID",
		// W3C trace context.
		"traceparent",
		"tracestate");

	// Never passed on, whatever a host adds: they say who calls or for whom, or they are meant for this host alone.
	private static readonly FrozenSet<string> _neverForwardedRequestHeaders = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"Cookie",
		"Authorization",
		"Proxy-Authorization",
		"X-API-Key",
		"Forwarded",
		"Host",
		UiHostEndpoints.ANTI_FORGERY_HEADER_NAME);

	// A page of this application's origin must not be given cookies, a cross-origin policy or the like by an API. Nor does
	// it learn an address from one: an API names its own addresses, which can be internal ones, and the forwarder rewrites
	// none, so all of them are dropped, relative ones too.
	private static readonly string[] _droppedResponseHeaders =
	[
		"Set-Cookie",
		"Set-Cookie2",
		"Clear-Site-Data",
		"WWW-Authenticate",
		"Alt-Svc",
		"Strict-Transport-Security",
		"Location",
		"Refresh",
		"Content-Location",
	];

	/// <summary>Says whether a request header is one the forwarder never passes on, not even for a host that asks.</summary>
	/// <param name="name">The name of the header.</param>
	/// <returns>
	/// <see langword="true"/> for the headers that say who calls, the host name of this application, the anti-forgery
	/// header, and the <c>X-Forwarded-</c> and <c>X-Original-</c> headers, which an API takes as statements of a proxy it
	/// trusts.
	/// </returns>
	public static bool IsNeverForwarded(string name)
		=> _neverForwardedRequestHeaders.Contains(name)
			|| name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("X-Original-", StringComparison.OrdinalIgnoreCase);

	/// <inheritdoc/>
	public override async ValueTask TransformRequestAsync(HttpContext httpContext, HttpRequestMessage proxyRequest, string destinationPrefix, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(httpContext);
		ArgumentNullException.ThrowIfNull(proxyRequest);

		await base.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken).ConfigureAwait(false);

		// The base copied everything, to the request or, for the headers that describe a body, to its content. What is
		// removed includes the browser's host name, so that the API gets its own.
		RemoveUnlisted(proxyRequest.Headers);

		if (proxyRequest.Content is { } content)
		{
			RemoveUnlisted(content.Headers);
		}

		if (credential is not null)
		{
			proxyRequest.Headers.Remove(credential.HeaderName);

			if (!proxyRequest.Headers.TryAddWithoutValidation(credential.HeaderName, credential.HeaderValue))
			{
				throw new InvalidOperationException($"'{credential.HeaderName}' cannot be sent as a request header.");
			}
		}

		proxyRequest.RequestUri = target;
	}

	/// <inheritdoc/>
	public override ValueTask<bool> TransformResponseAsync(HttpContext httpContext, HttpResponseMessage? proxyResponse, CancellationToken cancellationToken)
	{
		// Removed before they are copied, so that what the host itself sets, such as its cookie, stays.
		if (proxyResponse is not null)
		{
			// The headers that describe the body are copied to the browser as well.
			RemoveDropped(proxyResponse.Headers);
			RemoveDropped(proxyResponse.Content.Headers);
		}

		return base.TransformResponseAsync(httpContext, proxyResponse, cancellationToken);
	}

	private static void RemoveDropped(HttpHeaders headers)
	{
		List<string> dropped = [.. headers.NonValidated
			.Select(static header => header.Key)
			.Where(static name => _droppedResponseHeaders.Contains(name, StringComparer.OrdinalIgnoreCase)
				|| name.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase))];

		foreach (string name in dropped)
		{
			headers.Remove(name);
		}
	}

	private void RemoveUnlisted(HttpHeaders headers)
	{
		// Not validated: reading a name must not parse, and so change, the values that stay.
		List<string> unlisted = [.. headers.NonValidated
			.Select(static header => header.Key)
			.Where(name => IsNeverForwarded(name) || (!_forwardedRequestHeaders.Contains(name) && !additionalRequestHeaders.Contains(name)))];

		foreach (string name in unlisted)
		{
			headers.Remove(name);
		}
	}
}
