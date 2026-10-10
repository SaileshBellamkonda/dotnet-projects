// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// A primary handler that records every request it receives, with its body, and answers through a delegate.
/// </summary>
/// <param name="responder">Produces the response for a request; receives the recorded copy of the request.</param>
internal sealed class StubHttpMessageHandler(Func<RecordedRequest, Task<HttpResponseMessage>> responder) : HttpMessageHandler
{
	private readonly List<RecordedRequest> _requests = [];

	/// <summary>Gets the requests received so far, in arrival order.</summary>
	public IReadOnlyList<RecordedRequest> Requests
	{
		get
		{
			lock (_requests)
			{
				return [.. _requests];
			}
		}
	}

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		// Read before the body: reading buffers a content, which then reports a length that it was not sent with
		long? contentLength = request.Content?.Headers.ContentLength;
		string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		RecordedRequest recorded = new(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), body, request.Content?.Headers.ContentType?.ToString(), request.Headers.Accept.ToString(), contentLength);

		lock (_requests)
		{
			_requests.Add(recorded);
		}

		HttpResponseMessage response = await responder(recorded).ConfigureAwait(false);
		// A real handler sets it, and Refit needs it to build the exception of an error status
		response.RequestMessage ??= request;
		return response;
	}
}
