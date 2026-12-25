// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory server that exists only in memory: a handler that answers each request from a script and records what was sent. No socket is opened.
/// </summary>
internal sealed class StubRestServer : HttpMessageHandler
{
	private readonly Func<int, CancellationToken, Task<HttpResponseMessage>> _answer;

	private readonly ManualTimeProvider? _clock;

	/// <summary>Initializes a server whose answer to the request with a number, counted from zero, is made by <paramref name="answer"/>.</summary>
	public StubRestServer(Func<int, HttpResponseMessage> answer, ManualTimeProvider? clock = null)
		: this((number, _) => Task.FromResult(answer(number)), clock)
	{
	}

	/// <summary>Initializes a server that may take its time to answer.</summary>
	public StubRestServer(Func<int, CancellationToken, Task<HttpResponseMessage>> answer, ManualTimeProvider? clock = null)
	{
		_answer = answer;
		_clock = clock;
	}

	/// <summary>Gets what was sent, in order.</summary>
	public List<SentRequest> Requests { get; } = [];

	/// <summary>Makes a page with the given items and <c>next</c> member.</summary>
	/// <param name="items">The items, as JSON, separated by commas.</param>
	/// <param name="next">The link of the next page, or <see langword="null"/> for the last page.</param>
	public static HttpResponseMessage Page(string items, string? next = null) =>
		Json("{\"count\":2,\"next\":" + (next is null ? "null" : "\"" + next + "\"") + ",\"previous\":null,\"results\":[" + items + "]}");

	/// <summary>Makes an answer with a body and a status.</summary>
	public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
		new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

	/// <inheritdoc/>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		int number = Requests.Count;
		Requests.Add(new SentRequest(
			request.Method,
			request.RequestUri!,
			request.Headers.TryGetValues("Authorization", out IEnumerable<string>? authorization) ? string.Join('|', authorization) : null,
			string.Join(',', request.Headers.Accept),
			[.. request.Headers.Select(static header => header.Key)],
			_clock?.Elapsed ?? TimeSpan.Zero));

		HttpResponseMessage response = await _answer(number, cancellationToken).ConfigureAwait(false);

		// What a real handler sets; a test that imitates a followed redirect sets it itself.
		response.RequestMessage ??= request;
		return response;
	}
}

/// <summary>
/// One request as the server saw it.
/// </summary>
internal sealed record SentRequest(HttpMethod Method, Uri Address, string? Authorization, string Accept, IReadOnlyList<string> HeaderNames, TimeSpan At);
