// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace GoldBull.Connections.Pipeline;

/// <summary>Applies the time limits of a connection and sends a request again when that is safe.</summary>
/// <remarks>
/// <para>
/// A GET, HEAD or OPTIONS request and a request with an idempotency key are repeated after a network failure, an attempt past its time limit, a rate
/// limit refusal and the statuses 408, 500, 502, 503 and 504. <see cref="ConnectionRetryMode.RateLimitOnly"/> repeats any request after a rate limit
/// refusal, which did nothing. A wait that the service asks for is kept, unless it does not fit into the time limit of the request.
/// </para>
/// </remarks>
internal sealed class RetryHandler : DelegatingHandler
{
	/// <summary>The option that says that a request was sent again after new credentials, which happens once.</summary>
	public static readonly HttpRequestOptionsKey<bool> Reauthenticated = new("GoldBull.Connections.Reauthenticated");

	private const int MAX_BODY_BYTES = 4 * 1024 * 1024;

	private static readonly ResiliencePropertyKey<Call> s_call = new("GoldBull.Connections.Call");

	private readonly string _connectionName;
	private readonly ConnectionResilience _resilience;
	private readonly IRateLimitHintParser[] _parsers;
	private readonly TimeProvider _clock;
	private readonly ResiliencePipeline<HttpResponseMessage> _pipeline;
	private readonly ResiliencePipeline<HttpResponseMessage> _attempt;
	private readonly RateGate? _rate;

	/// <summary>Initializes the handler of one connection.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="resilience">Its time limits and retries.</param>
	/// <param name="parsers">The rate limit parsers of every connection type.</param>
	/// <param name="clock">The time.</param>
	/// <param name="rate">The rate of the connection, or <see langword="null"/> when it has none. The handler disposes it.</param>
	public RetryHandler(
		ConnectionDefinition connection, ConnectionResilience resilience, IEnumerable<IRateLimitHintParser> parsers, TimeProvider clock, RateGate? rate)
	{
		_rate = rate;
		_connectionName = connection.Name;
		_resilience = resilience;
		_parsers = [.. parsers.Where(parser => parser.ConnectionType.Equals(connection.Type, StringComparison.OrdinalIgnoreCase))];
		_clock = clock;

		ResiliencePipelineBuilder<HttpResponseMessage> builder = new() { TimeProvider = clock };
		_ = builder.AddTimeout(new TimeoutStrategyOptions
		{
			TimeoutGenerator = static arguments => ValueTask.FromResult(arguments.Context.Properties.GetValue(s_call, default!).Timeout),
		});
		if (resilience.MaxRetries > 0)
		{
			_ = builder.AddRetry(new RetryStrategyOptions<HttpResponseMessage>
			{
				MaxRetryAttempts = resilience.MaxRetries,
				Delay = resilience.Delay,
				BackoffType = DelayBackoffType.Exponential,
				UseJitter = true,
				ShouldHandle = arguments => ValueTask.FromResult(Repeats(arguments.Context.Properties.GetValue(s_call, default!), arguments.Outcome)),
				DelayGenerator = arguments => ValueTask.FromResult(arguments.Outcome.Result is { } response ? Asked(response, out _) : null),
			});
		}

		_pipeline = builder.Build();

		// Apart, so that the wait for a permit is not counted into the time of an attempt
		_attempt = new ResiliencePipelineBuilder<HttpResponseMessage> { TimeProvider = clock }
			.AddTimeout(new TimeoutStrategyOptions { Timeout = resilience.AttemptTimeout })
			.Build();
	}

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		request.Options.Set(Reauthenticated, false);

		ConnectionRetryMode mode = request.Options.TryGetValue(ConnectionRequestOptions.RetryMode, out ConnectionRetryMode chosen) ? chosen : ConnectionRetryMode.Default;
		bool safe = request.Method == HttpMethod.Get || request.Method == HttpMethod.Head || request.Method == HttpMethod.Options
			|| (request.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? key) && !string.IsNullOrEmpty(key));
		bool all = mode != ConnectionRetryMode.Never && safe;
		bool rate = mode != ConnectionRetryMode.Never && (safe || mode == ConnectionRetryMode.RateLimitOnly);

		// A body is sent again only from memory. One whose length says it is too large for that is sent once. One without a length is read to learn it,
		// cannot be sent after that, and is refused when it is too large
		if (rate && _resilience.MaxRetries > 0 && request.Content is { } content)
		{
			if (content.Headers.ContentLength > MAX_BODY_BYTES)
			{
				all = rate = false;
			}
			else
			{
				await BufferAsync(content, cancellationToken).ConfigureAwait(false);
			}
		}

		// SocketsHttpHandler sends a request without a body again by itself when the connection closes before an answer, a write included
		bool empty = !all && request.Content is null && request.Method != HttpMethod.Get && request.Method != HttpMethod.Head && request.Method != HttpMethod.Options;
		if (empty)
		{
			request.Content = new ByteArrayContent([]);
		}

		TimeSpan timeout = request.Options.TryGetValue(ConnectionRequestOptions.Timeout, out TimeSpan own)
			? ConnectionResilience.Bounded(own)
			: _resilience.Timeout;

		ResilienceContext context = ResilienceContextPool.Shared.Get(cancellationToken);
		try
		{
			context.Properties.Set(s_call, new Call(all, rate, timeout, _clock.GetTimestamp()));
			return await _pipeline.ExecuteAsync(
				async attempt =>
				{
					if (_rate is not null)
					{
						await _rate.WaitAsync(attempt.CancellationToken).ConfigureAwait(false);
					}

					return await _attempt.ExecuteAsync(
						async token => await base.SendAsync(request, token).ConfigureAwait(false),
						attempt.CancellationToken).ConfigureAwait(false);
				},
				context).ConfigureAwait(false);
		}
		catch (TimeoutRejectedException)
		{
			throw new ConnectionException(_connectionName, ConnectionFailureReason.Timeout);
		}
		finally
		{
			ResilienceContextPool.Shared.Return(context);
			if (empty)
			{
				request.Content = null;
			}
		}
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
		throw new NotSupportedException("The client of a connection sends asynchronously only.");

	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_rate?.Dispose();
		}

		base.Dispose(disposing);
	}

	private async Task BufferAsync(HttpContent content, CancellationToken cancellationToken)
	{
		try
		{
			await content.LoadIntoBufferAsync(MAX_BODY_BYTES, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
		{
			throw new ConnectionException(_connectionName, ConnectionFailureReason.RequestRefused);
		}
	}

	private bool Repeats(Call call, Outcome<HttpResponseMessage> outcome)
	{
		if (outcome.Result is not { } response)
		{
			return call.All && outcome.Exception is HttpRequestException or TimeoutRejectedException;
		}

		TimeSpan? asked = Asked(response, out bool limited);
		bool passes = limited
			? call.Rate
			: call.All && response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway
				or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

		return passes && !(asked >= call.Timeout - _clock.GetElapsedTime(call.Start));
	}

	// The wait that the service asks for, and whether the answer is a rate limit refusal
	private TimeSpan? Asked(HttpResponseMessage response, out bool limited)
	{
		DateTimeOffset now = _clock.GetUtcNow();
		foreach (IRateLimitHintParser parser in _parsers)
		{
			if (parser.TryGetRetryDelay(response, now, out TimeSpan hint))
			{
				limited = true;
				return hint > TimeSpan.Zero ? hint : TimeSpan.Zero;
			}
		}

		limited = response.StatusCode == HttpStatusCode.TooManyRequests;
		TimeSpan? after = response.Headers.RetryAfter is { } header ? header.Delta ?? (header.Date - now) : null;
		return after < TimeSpan.Zero ? TimeSpan.Zero : after;
	}

	private sealed record Call(bool All, bool Rate, TimeSpan Timeout, long Start);
}
