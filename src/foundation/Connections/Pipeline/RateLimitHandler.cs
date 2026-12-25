// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>Holds the requests of one connection to its rate, as a token bucket of this process.</summary>
/// <param name="connectionName">The name of the connection.</param>
/// <param name="resilience">The rate and the time limit of the connection.</param>
/// <param name="clock">The time.</param>
/// <remarks>
/// <para>
/// A request that would have to wait longer than the time limit of the connection fails at once. Other hosts have buckets of their own.
/// </para>
/// </remarks>
internal sealed class RateLimitHandler(string connectionName, ConnectionResilience resilience, TimeProvider clock) : DelegatingHandler
{
	private readonly Lock _gate = new();
	private readonly long _start = clock.GetTimestamp();
	private readonly TimeSpan _interval = TimeSpan.FromSeconds(1 / resilience.PermitsPerSecond.GetValueOrDefault(1));
	private TimeSpan _next;

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		TimeSpan wait = Take();
		if (wait > TimeSpan.Zero)
		{
			await Task.Delay(wait, clock, cancellationToken).ConfigureAwait(false);
		}

		return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
		throw new NotSupportedException("The client of a connection sends asynchronously only.");

	// Takes the next place in the line, and says how long it is until then
	private TimeSpan Take()
	{
		lock (_gate)
		{
			TimeSpan now = clock.GetElapsedTime(_start);
			TimeSpan turn = _next > now ? _next : now;
			TimeSpan wait = turn - now - (_interval * (resilience.Burst - 1));
			if (wait > resilience.Timeout)
			{
				throw new ConnectionException(connectionName, ConnectionFailureReason.Timeout);
			}

			_next = turn + _interval;
			return wait;
		}
	}
}
