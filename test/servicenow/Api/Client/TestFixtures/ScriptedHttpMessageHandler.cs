// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client.TestFixtures;

/// <summary>
/// A primary <see cref="HttpMessageHandler"/> that plays back a script of outcomes and records every request it receives.
/// </summary>
/// <remarks>
/// The last step repeats once the script is exhausted, so a one-step script models a persistent failure.
/// </remarks>
/// <param name="script">The outcomes to play back, in order. Must not be empty.</param>
internal sealed class ScriptedHttpMessageHandler(params ScriptedStep[] script) : HttpMessageHandler
{
	private readonly Lock _gate = new();
	private readonly List<RecordedRequest> _requests = [];

	/// <summary>
	/// Gets a value indicating whether the handler sends the request content the way a real transport does: serialized to the wire on every attempt, not read once into a buffer
	/// that a replay reuses. A stream that cannot be rewound then fails on the second attempt.
	/// </summary>
	/// <value><see langword="true"/> to stream the content; the default, <see langword="false"/>, buffers it and records the body.</value>
	public bool StreamsRequestContent { get; init; }

	/// <summary>
	/// Gets the number of requests the handler has received.
	/// </summary>
	public int CallCount
	{
		get
		{
			lock (_gate)
			{
				return _requests.Count;
			}
		}
	}

	/// <summary>
	/// Gets a snapshot of the requests the handler has received, in arrival order.
	/// </summary>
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
		string? body = null;
		if (request.Content is not null)
		{
			if (StreamsRequestContent)
			{
				await request.Content.CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		ScriptedStep step;
		lock (_gate)
		{
			step = script[Math.Min(_requests.Count, script.Length - 1)];
			_requests.Add(new RecordedRequest(request.Method, request.RequestUri, body));
		}

		return step.CreateResponse(request);
	}
}
