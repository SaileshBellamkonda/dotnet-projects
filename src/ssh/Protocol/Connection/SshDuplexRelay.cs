// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// Copies what two connections send to each other, as a forwarded channel needs it.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 5.3 and 7.2.
/// </para>
/// </remarks>
public static class SshDuplexRelay
{
	// The most a channel packet carries here.
	private const int BUFFER_SIZE = 32 * 1024;

	// Temporary: finds where a relay stays on Windows. To be removed.
	internal static Action<string>? Trace;

	// How long what a closed channel still holds may take to move on, counted from the last bytes that did.
	private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(5);

	/// <summary>Copies both ways until both sides have sent their end of file, or one of them fails.</summary>
	/// <param name="near">One side.</param>
	/// <param name="far">The other side.</param>
	/// <param name="linger">
	/// How long <paramref name="near"/> may stay silent once <paramref name="far"/> has sent its end of file;
	/// <see cref="Timeout.InfiniteTimeSpan"/> waits for the end of file of <paramref name="near"/>.
	/// </param>
	/// <param name="timeProvider">What measures <paramref name="linger"/>; <see langword="null"/> is the system clock.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing more is copied.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="near"/> or <paramref name="far"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <remarks>
	/// <para>
	/// An end of file is passed on with <see cref="ISshDuplex.CompleteWritesAsync"/>, and the other direction goes on. A
	/// side that cannot be read ends both directions, and no failure of a side is thrown. When a side can no longer be
	/// written, as a channel that closed cannot, what it had sent is still passed on. Neither side is disposed.
	/// </para>
	/// </remarks>
	public static Task RelayAsync(
		ISshDuplex near,
		ISshDuplex far,
		TimeSpan linger,
		TimeProvider? timeProvider = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(near);
		ArgumentNullException.ThrowIfNull(far);

		return RunAsync(near, far, linger, timeProvider ?? TimeProvider.System, cancellationToken);
	}

	private static async Task RunAsync(ISshDuplex near, ISshDuplex far, TimeSpan linger, TimeProvider time, CancellationToken cancellationToken)
	{
		// What the waits below start is stopped with the relay, so that nothing stays registered on the caller's token.
		using CancellationTokenSource done = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task cancelled = Task.Delay(Timeout.Infinite, done.Token);
		using Direction outward = new(near, far, time, done.Token);
		using Direction back = new(far, near, time, done.Token);
		Task? nearClosed = (near as ISshChannel)?.Closed;
		Task? farClosed = (far as ISshChannel)?.Closed;
		bool lingering = false;

		try
		{
			while ((!outward.Copy.IsCompleted || !back.Copy.IsCompleted) && !outward.SourceFailed && !back.SourceFailed)
			{
				Task?[] events = [outward.Copy, back.Copy, nearClosed, farClosed];
				List<Task> next = [cancelled, .. events.OfType<Task>().Where(static task => !task.IsCompleted)];

				if (outward.Limit is not null || back.Limit is not null)
				{
					next.Add(Task.Delay(Min(outward.Remaining, back.Remaining), time, done.Token));
				}

				Trace?.Invoke($"{near.GetHashCode()} wait out={outward.Copy.Status} back={back.Copy.Status} farClosed={farClosed?.IsCompleted}");
				await Task.WhenAny(next).ConfigureAwait(false);
				Trace?.Invoke($"{near.GetHashCode()} woke out={outward.Copy.Status} back={back.Copy.Status} farClosed={farClosed?.IsCompleted}");
				cancellationToken.ThrowIfCancellationRequested();

				// A channel that closed takes nothing more; the direction that reads from it has only its rest to pass on.
				// The same holds for a side that can no longer be written.
				if (nearClosed?.IsCompleted == true || back.DestinationFailed)
				{
					back.Cancel();
					outward.LimitTo(DrainLimit);
				}

				if (farClosed?.IsCompleted == true || outward.DestinationFailed)
				{
					outward.Cancel();
					back.LimitTo(DrainLimit);
				}

				// The far side has sent all it has: the near one is given time to finish.
				if (!lingering && back.Copy.IsCompletedSuccessfully && linger != Timeout.InfiniteTimeSpan)
				{
					lingering = true;
					outward.LimitTo(linger);
				}

				outward.CancelWhenIdle();
				back.CancelWhenIdle();
			}
		}
		finally
		{
			Trace?.Invoke($"{near.GetHashCode()} cancel out={outward.Copy.Status} back={back.Copy.Status}");
			await done.CancelAsync().ConfigureAwait(false);
			Trace?.Invoke($"{near.GetHashCode()} cancelled out={outward.Copy.Status} back={back.Copy.Status}");
			await Task.WhenAll(outward.Copy, back.Copy).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		cancellationToken.ThrowIfCancellationRequested();
	}

	private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;

	// One way of the copy, with the time it may be idle once it has been given a limit.
	private sealed class Direction : IDisposable
	{
		private readonly TimeProvider _time;
		private readonly CancellationTokenSource _stop;
		private long _moved;
		private bool _sourceFailed;
		private bool _destinationFailed;

		public Direction(ISshDuplex source, ISshDuplex destination, TimeProvider time, CancellationToken cancellationToken)
		{
			_time = time;
			_stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			_moved = time.GetTimestamp();
			Copy = CopyAsync(source, destination, _stop.Token);
		}

		public Task Copy { get; }

		public bool SourceFailed => Volatile.Read(ref _sourceFailed);

		public bool DestinationFailed => Volatile.Read(ref _destinationFailed);

		public TimeSpan? Limit { get; private set; }

		// How long until the limit is reached; a long wait when there is nothing to stop.
		public TimeSpan Remaining
		{
			get
			{
				if (Limit is not TimeSpan limit || Copy.IsCompleted || _stop.IsCancellationRequested)
				{
					return TimeSpan.FromHours(1);
				}

				TimeSpan left = limit - _time.GetElapsedTime(Volatile.Read(ref _moved));

				return left > TimeSpan.Zero ? left : TimeSpan.Zero;
			}
		}

		public void LimitTo(TimeSpan limit)
		{
			if (Limit is null || limit < Limit)
			{
				Limit = limit;
				Volatile.Write(ref _moved, _time.GetTimestamp());
			}
		}

		public void CancelWhenIdle()
		{
			if (Remaining == TimeSpan.Zero)
			{
				Cancel();
			}
		}

		[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The cancellation is wanted before the next look at the direction.")]
		public void Cancel() => _stop.Cancel();

		public void Dispose() => _stop.Dispose();

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A side that fails ends the copy; the failure is not the caller's.")]
		private async Task CopyAsync(ISshDuplex source, ISshDuplex destination, CancellationToken cancellationToken)
		{
			await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
			byte[] buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
			bool writing = false;

			Trace?.Invoke($"copy from {source.GetType().Name} starts");

			try
			{
				int read;

				while ((read = await source.Stream.ReadAsync(buffer.AsMemory(0, BUFFER_SIZE), cancellationToken).ConfigureAwait(false)) > 0)
				{
					writing = true;
					await destination.Stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
					await destination.Stream.FlushAsync(cancellationToken).ConfigureAwait(false);
					writing = false;
					Volatile.Write(ref _moved, _time.GetTimestamp());
				}

				Trace?.Invoke($"copy from {source.GetType().Name} read the end");
				writing = true;
				await destination.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
				Volatile.Write(ref writing ? ref _destinationFailed : ref _sourceFailed, true);
			}
			finally
			{
				Trace?.Invoke($"copy from {source.GetType().Name} ends, cancelled={cancellationToken.IsCancellationRequested} source={_sourceFailed} destination={_destinationFailed}");
				// What was forwarded does not stay in a buffer that another part of the process will rent.
				ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
			}
		}
	}
}
