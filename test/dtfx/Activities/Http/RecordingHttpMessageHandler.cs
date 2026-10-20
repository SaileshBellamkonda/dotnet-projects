// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// An in-process <see cref="HttpMessageHandler"/> that records each request it receives and answers with a configurable response, so the real Refit client can be exercised without a network.
/// </summary>
internal sealed class RecordingHttpMessageHandler : HttpMessageHandler
{
	private readonly Lock _gate = new();
	private readonly List<RecordedRequest> _requests = [];

	/// <summary>Gets or sets the function that builds the response for a request. The default answers <c>200 OK</c> with an empty JSON object.</summary>
	public Func<RecordedRequest, HttpResponseMessage> Respond { get; set; } = static _ => new HttpResponseMessage(HttpStatusCode.OK)
	{
		Content = new StringContent("{}", Encoding.UTF8, "application/json"),
	};

	/// <summary>Gets the requests received so far, in order.</summary>
	public IReadOnlyList<RecordedRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		string? content = request.Content is null
			? null
			: await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		Dictionary<string, string[]> headers = request.Headers.ToDictionary(static h => h.Key, static h => h.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
		RecordedRequest recorded = new(request.Method.Method, request.RequestUri, headers, content, request.Content?.Headers.ContentType?.MediaType);
		lock (_gate)
		{
			_requests.Add(recorded);
		}

		return Respond(recorded);
	}

	/// <summary>
	/// One request the handler received.
	/// </summary>
	/// <param name="Method">The HTTP method.</param>
	/// <param name="RequestUri">The request URI as the client built it.</param>
	/// <param name="Headers">The request headers (not the content headers).</param>
	/// <param name="Content">The request body text, or <see langword="null"/> when the request had no content.</param>
	/// <param name="ContentType">The media type of the content, or <see langword="null"/>.</param>
	internal sealed record RecordedRequest(string Method, Uri? RequestUri, IReadOnlyDictionary<string, string[]> Headers, string? Content, string? ContentType);
}
