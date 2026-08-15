// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Gives up on a request that the workflow API has not answered in time, with an error that tells the caller what
/// happened.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Why not <see cref="HttpClient.Timeout"/>.</strong> It ends a request with a <see cref="TaskCanceledException"/>,
/// which is an <see cref="OperationCanceledException"/>, and a screen reads that as "the user left the page" and says
/// nothing. A screen that waited for an API that never answers would then stay on its spinner for good. This handler
/// links its own timeout to the request and, when that timeout and not the caller's token ends the request, throws an
/// <see cref="HttpRequestException"/> whose <see cref="Exception.InnerException"/> is a <see cref="WorkflowApiTimeoutException"/>
/// (a <see cref="TimeoutException"/>): the same kind of failure as an API that cannot be reached, which every screen shows as
/// an error with a way to try again. A cancellation by the caller stays an <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// <strong>Two limits.</strong> A request waits for <c>timeout</c>, <see cref="WorkflowApiClientOptions.RequestTimeout"/> in
/// the registrations, unless the client interface marked its operation as long-running, which waits for
/// <c>longTimeout</c>, <see cref="WorkflowApiClientOptions.LongRequestTimeout"/>. The marker is the request header
/// <c>X-GoldBull-Request-Timeout: long</c>. It belongs to the clients and nothing else: the handler reads it and removes it
/// from every request that passes through, so it never reaches the API or a proxy. A client built without this handler,
/// with <see cref="WorkflowApiClientFactory"/> over an <see cref="HttpClient"/> of the host's own, sends it as an unknown
/// header, which the API ignores.
/// </para>
/// <para>
/// The limit is the wait until the response headers arrive, as <see cref="HttpClient.Timeout"/> is: a body that stalls after
/// that is not bounded by it. The clients registered by
/// <see cref="WorkflowApiClientServiceCollectionExtensions"/> leave that property infinite and this handler is the only
/// limit. A request that asks for <c>text/event-stream</c> passes through untouched, because the stream stays open by design and
/// has its own bound on connecting where it is read.
/// </para>
/// <para>
/// One handler serves every request of a pipeline, so it keeps nothing between them. A host that builds its own
/// <see cref="HttpClient"/> puts it in front of the primary handler and sets <see cref="HttpClient.Timeout"/> to
/// <see cref="Timeout.InfiniteTimeSpan"/>.
/// </para>
/// </remarks>
public sealed class WorkflowApiTimeoutHandler : DelegatingHandler
{
	/// <summary>The name of the header that marks a request as long-running. Internal to the clients: removed before the request leaves.</summary>
	internal const string LONG_REQUEST_HEADER = "X-GoldBull-Request-Timeout";

	/// <summary>The value of <see cref="LONG_REQUEST_HEADER"/> that marks a request as long-running.</summary>
	internal const string LONG_REQUEST_VALUE = "long";

	/// <summary>The header line that a client interface puts on an operation that runs long: <c>X-GoldBull-Request-Timeout: long</c>.</summary>
	internal const string LONG_REQUEST_MARKER = LONG_REQUEST_HEADER + ": " + LONG_REQUEST_VALUE;

	private const string EVENT_STREAM = "text/event-stream";

	private readonly TimeSpan _timeout;
	private readonly TimeSpan _longTimeout;
	private readonly TimeProvider _timeProvider;

	/// <summary>
	/// Initializes a new instance of the <see cref="WorkflowApiTimeoutHandler"/> class.
	/// </summary>
	/// <param name="timeout">How long a request may wait for the answer: more than zero and at most <see cref="WorkflowApiClientOptions.MaximumRequestTimeout"/>.</param>
	/// <param name="longTimeout">How long a request that the client marked as long-running may wait: more than zero and at most <see cref="WorkflowApiClientOptions.MaximumLongRequestTimeout"/>.</param>
	/// <param name="timeProvider">The clock that measures the wait, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> or <paramref name="longTimeout"/> is not more than zero, or is more than its maximum.</exception>
	public WorkflowApiTimeoutHandler(TimeSpan timeout, TimeSpan longTimeout, TimeProvider? timeProvider = null)
	{
		if (!WorkflowApiClientOptions.IsValidRequestTimeout(timeout))
		{
			throw new ArgumentOutOfRangeException(
				nameof(timeout),
				timeout,
				"The request timeout must be more than zero and at most the maximum of the client options.");
		}

		if (!WorkflowApiClientOptions.IsValidLongRequestTimeout(longTimeout))
		{
			throw new ArgumentOutOfRangeException(
				nameof(longTimeout),
				longTimeout,
				"The long request timeout must be more than zero and at most the maximum of the client options.");
		}

		_timeout = timeout;
		_longTimeout = longTimeout;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <inheritdoc />
	/// <exception cref="HttpRequestException">The request was not answered within its limit; <see cref="Exception.InnerException"/> is a <see cref="WorkflowApiTimeoutException"/>.</exception>
	/// <remarks>
	/// An <see cref="OperationCanceledException"/> reaches the caller only when <paramref name="cancellationToken"/> was
	/// canceled, or when the inner handler ended the request for a reason of its own.
	/// </remarks>
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		// First, and for every request: the marker is the clients' own and must not leave, whatever the request is.
		bool isLong = TakeLongMarker(request);

		if (AsksForAnEventStream(request))
		{
			return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}

		TimeSpan limit = isLong ? _longTimeout : _timeout;

		using CancellationTokenSource timeout = new(limit, _timeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

		try
		{
			return await base.SendAsync(request, linked.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			WorkflowApiTimeoutException timedOut = new(limit, exception);

			throw new HttpRequestException(timedOut.Message, timedOut);
		}
	}

	/// <summary>Reads and removes the marker of a long-running request.</summary>
	/// <param name="request">The request that is about to be sent.</param>
	/// <returns><see langword="true"/> if the request carried the marker with the value <c>long</c>; otherwise <see langword="false"/>.</returns>
	private static bool TakeLongMarker(HttpRequestMessage request)
	{
		if (!request.Headers.TryGetValues(LONG_REQUEST_HEADER, out IEnumerable<string>? values))
		{
			return false;
		}

		// Read before it is removed; a value other than "long" is no marker, and is removed all the same.
		bool isLong = values.Any(static value => string.Equals(value.Trim(), LONG_REQUEST_VALUE, StringComparison.OrdinalIgnoreCase));
		_ = request.Headers.Remove(LONG_REQUEST_HEADER);

		return isLong;
	}

	private static bool AsksForAnEventStream(HttpRequestMessage request)
		=> request.Headers.Accept.Any(static accept => string.Equals(accept.MediaType, EVENT_STREAM, StringComparison.OrdinalIgnoreCase));
}
