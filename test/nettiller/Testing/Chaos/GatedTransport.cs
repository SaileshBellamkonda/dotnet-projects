// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Chaos;

/// <summary>
/// A transport that stands in front of the transport of the in-memory device and can be made to hold a session in the middle of an operation: after the write of a chosen line the device has answered, but the answer is withheld and the wait of the session
/// blocks until the test lets it go, in a carrier that ignores the cancellation token of the wait, as a library that reads with a blocking call does. It can also make the answer to the next write arrive late on the manual clock, or arrive in pieces that trickle in at fixed intervals of it.
/// </summary>
/// <remarks>
/// The package offers no hold fault, and a race needs a call that is still running when the test acts, so the hold is a test double of this folder and not production code. It can be aborted, as a transport that a blocked call can be freed from is: <see cref="Abort"/> lets a held wait go
/// and the transport is no longer alive from then on. Nothing sleeps: a held wait is a task that the test completes, and the wait for a late answer advances the manual clock to the moment the answer is due, or by its own timeout when that comes first.
/// </remarks>
/// <param name="inner">The transport of the in-memory device.</param>
/// <param name="gates">The factory that created this transport and decides when a write holds it.</param>
/// <param name="time">The manual clock that the wait for a late answer advances.</param>
internal sealed class GatedTransport(IDeviceTransport inner, DeviceGates gates, ManualTimeProvider time) : IDeviceTransport, IAbortableTransport
{
	private readonly List<(TimeSpan At, string Line)> _writes = [];

	private readonly Queue<(TimeSpan Due, string Text)> _late = new();

	private TaskCompletionSource? _release;

	private TimeSpan? _nextAnswerDelay;

	private volatile bool _aborted;

	private int _aborts;

	/// <summary>Gets what the session wrote, one entry for each write, without its line ending.</summary>
	/// <value>The lines written so far, in order.</value>
	internal IReadOnlyList<string> Writes
	{
		get
		{
			lock (_writes)
			{
				return [.. _writes.Select(static write => write.Line)];
			}
		}
	}

	/// <summary>Gets when the session wrote, one entry for each write.</summary>
	/// <value>The time of the manual clock at each write so far, in order.</value>
	internal IReadOnlyList<TimeSpan> WriteTimes
	{
		get
		{
			lock (_writes)
			{
				return [.. _writes.Select(static write => write.At)];
			}
		}
	}

	/// <summary>Gets how many times the session aborted the transport.</summary>
	/// <value>The number of calls to <see cref="Abort"/> so far.</value>
	internal int Aborts => Volatile.Read(ref _aborts);

	/// <inheritdoc/>
	public bool IsAlive => !_aborted && inner.IsAlive;

	/// <summary>Makes the answer to the next write readable only after a time on the manual clock, counted from that write.</summary>
	/// <param name="delay">How long after the write the answer is readable.</param>
	internal void DelayNextAnswer(TimeSpan delay) => _nextAnswerDelay = delay;

	/// <summary>Lets a held wait go on, as the device answering at last.</summary>
	internal void Release() => _release?.TrySetResult();

	/// <inheritdoc/>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		await inner.WriteAsync(data, cancellationToken);
		string line = data.TrimEnd('\r', '\n');
		lock (_writes)
		{
			_writes.Add((time.Elapsed, line));
		}

		if (_nextAnswerDelay is { } delay)
		{
			_nextAnswerDelay = null;
			string answer = inner.ReadAvailable();
			if (answer.Length > 0)
			{
				lock (_late)
				{
					_late.Enqueue((time.Elapsed + delay, answer));
				}
			}
		}

		if (gates.TrickleOf(line) is { } trickle)
		{
			string answer = inner.ReadAvailable();
			if (answer.Length > 0)
			{
				lock (_late)
				{
					_late.Enqueue((time.Elapsed, answer[..^1]));
					for (int piece = 1; piece <= trickle.Pieces; piece++)
					{
						_late.Enqueue((time.Elapsed + (trickle.Interval * piece), trickle.Padding));
					}

					_late.Enqueue((time.Elapsed + (trickle.Interval * (trickle.Pieces + 1)), answer[^1..]));
				}
			}
		}

		gates.AfterWrite?.Invoke(line);
		if (gates.Holds(line, this))
		{
			_release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		if (_release is { Task.IsCompleted: false })
		{
			return string.Empty;
		}

		lock (_late)
		{
			if (_late.Count > 0)
			{
				return _late.Peek().Due <= time.Elapsed ? _late.Dequeue().Text : string.Empty;
			}
		}

		return inner.ReadAvailable();
	}

	/// <inheritdoc/>
	public async ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		if (_release is { Task.IsCompleted: false } release)
		{
			HeldToken = cancellationToken;
			gates.SignalEntered();

			// The wait ignores its token, as a blocking call of a wire library does; only the release or an abort ends it.
			await release.Task;
			if (_aborted)
			{
				return false;
			}
		}

		TimeSpan? left = null;
		lock (_late)
		{
			if (_late.Count > 0)
			{
				left = _late.Peek().Due - time.Elapsed;
			}
		}

		if (left is { } until)
		{
			if (until <= TimeSpan.Zero)
			{
				return true;
			}

			bool arrives = timeout < TimeSpan.Zero || until <= timeout;
			time.Advance(arrives ? until : timeout);
			return arrives;
		}

		return await inner.WaitForDataAsync(timeout, cancellationToken);
	}

	/// <summary>Gets the token of the wait that is held, or of the last one that was: a held wait ignores it, so a scenario reads it to see that the session has cancelled the call.</summary>
	/// <value>The token; <see cref="CancellationToken.None"/> before any wait was held.</value>
	internal CancellationToken HeldToken { get; private set; }

	/// <summary>Frees a held wait and marks the transport closed.</summary>
	public void Abort()
	{
		_ = Interlocked.Increment(ref _aborts);
		_aborted = true;
		_release?.TrySetResult();
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => inner.DisposeAsync();
}
