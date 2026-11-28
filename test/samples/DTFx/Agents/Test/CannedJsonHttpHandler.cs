// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// An HTTP handler that answers every request with one canned response and records what was asked, so the JSON HTTP activities run their real client stack without a network.
/// </summary>
/// <param name="statusCode">The status code of every response.</param>
/// <param name="body">The body of every response.</param>
/// <param name="mediaType">The media type of the body.</param>
internal sealed class CannedJsonHttpHandler(HttpStatusCode statusCode, string body, string mediaType = "application/json") : HttpMessageHandler
{
	private readonly ConcurrentQueue<Request> _requests = new();

	/// <summary>Gets every request received so far, in arrival order.</summary>
	public IReadOnlyList<Request> Requests => [.. _requests];

	/// <inheritdoc/>
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		_requests.Enqueue(new Request(request.Method.Method, request.RequestUri!.PathAndQuery));
		HttpResponseMessage response = new(statusCode) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
		return Task.FromResult(response);
	}

	/// <summary>One received request.</summary>
	/// <param name="Method">The HTTP method.</param>
	/// <param name="PathAndQuery">The path and query of the request URI.</param>
	internal sealed record Request(string Method, string PathAndQuery);
}
