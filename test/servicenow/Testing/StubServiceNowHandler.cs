// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.ServiceNow.Testing;

/// <summary>
/// An <see cref="HttpMessageHandler"/> that records every request and answers it from a script, so the real Refit client and the real
/// response transformer run without a network.
/// </summary>
/// <param name="respond">Creates the response for a request. Called once per request that reaches the handler, so a retried request calls it again; it must return a new response each time.</param>
public sealed class StubServiceNowHandler(Func<RecordedRequest, HttpResponseMessage> respond) : HttpMessageHandler
{
	private readonly List<RecordedRequest> _requests = [];

	private readonly Lock _sync = new();

	/// <summary>
	/// Gets the requests received so far, in order.
	/// </summary>
	/// <value>A snapshot of the recorded requests.</value>
	public IReadOnlyList<RecordedRequest> Requests
	{
		get
		{
			lock (_sync)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>
	/// Creates a JSON response.
	/// </summary>
	/// <param name="statusCode">The HTTP status.</param>
	/// <param name="json">The body.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Json(HttpStatusCode statusCode, string json)
	{
		HttpResponseMessage response = new(statusCode)
		{
			Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
		};
		return response;
	}

	/// <summary>
	/// Creates a 200 response whose body is the <c>{"result": ...}</c> envelope the Table API uses.
	/// </summary>
	/// <param name="resultJson">The JSON of the <c>result</c> member.</param>
	/// <returns>The response.</returns>
	public static HttpResponseMessage Envelope(string resultJson) => Json(HttpStatusCode.OK, $$"""{"result":{{resultJson}}}""");

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		RecordedRequest recorded = new(request.Method, request.RequestUri ?? throw new InvalidOperationException("The request has no URI."), body);
		lock (_sync)
		{
			_requests.Add(recorded);
		}

		// Refit reads the request back from the response when it builds an error, so a scripted response is tied to its request.
		HttpResponseMessage response = respond(recorded);
		response.RequestMessage ??= request;
		return response;
	}
}
