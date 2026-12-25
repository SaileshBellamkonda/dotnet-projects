// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>Holds the sends of one connection to its rate, as a token bucket of this process. Every send takes a permit, a repeated one too.</summary>
/// <param name="connectionName">The name of the connection.</param>
/// <param name="resilience">The rate and the time limit of the connection.</param>
/// <param name="clock">The time.</param>
/// <remarks>
/// <para>
/// Senders wait in line and a permit is taken when the turn has come, so that one that stops waiting takes nothing. A send that would have to wait
/// longer than the time limit of the connection fails at once. Other hosts have buckets of their own.
/// </para>
/// </remarks>
internal sealed class RateGate(string connectionName, ConnectionResilience resilience, TimeProvider clock) : IDisposable
{
	private readonly SemaphoreSlim _line = new(1, 1);
	private readonly Lock _gate = new();
	private readonly long _start = clock.GetTimestamp();
	private readonly TimeSpan _interval = TimeSpan.FromSeconds(1 / resilience.PermitsPerSecond.GetValueOrDefault(1));
	private TimeSpan _next;
	private int _waiting;

	/// <summary>Waits for the permit of one send.</summary>
	/// <param name="cancellationToken">A token that ends the waiting.</param>
	/// <returns>A task that ends when the send may go.</returns>
	/// <exception cref="ConnectionException">Thrown when the turn would come after the time limit of the connection.</exception>
	public async ValueTask WaitAsync(CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			if (Wait(ahead: _waiting) > resilience.Timeout)
			{
				throw new ConnectionException(connectionName, ConnectionFailureReason.Timeout);
			}

			_waiting++;
		}

		try
		{
			await _line.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				TimeSpan wait;
				lock (_gate)
				{
					wait = Wait(ahead: 0);
				}

				if (wait > TimeSpan.Zero)
				{
					await Task.Delay(wait, clock, cancellationToken).ConfigureAwait(false);
				}

				lock (_gate)
				{
					TimeSpan now = clock.GetElapsedTime(_start);
					_next = (_next > now ? _next : now) + _interval;
				}
			}
			finally
			{
				_ = _line.Release();
			}
		}
		finally
		{
			lock (_gate)
			{
				_waiting--;
			}
		}
	}

	/// <inheritdoc />
	public void Dispose() => _line.Dispose();

	// How long until a sender with this many ahead of it may send; called under the lock
	private TimeSpan Wait(int ahead)
	{
		TimeSpan now = clock.GetElapsedTime(_start);
		TimeSpan turn = (_next > now ? _next : now) + (_interval * ahead);
		return turn - now - (_interval * (resilience.Burst - 1));
	}
}
