// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The events of a device that a test scripts, for an operation that streams and needs no protocol.
/// </summary>
/// <typeparam name="TEvent">The type of an event.</typeparam>
/// <remarks>
/// <para>A test emits events when it likes, and ends the source, fails it or leaves it running.</para>
/// <para>The source holds every event that was not read, without a bound: a burst reaches the reader as fast as the reader takes it, so a bound of the code under test is the one that shows. It is safe to use from several threads.</para>
/// </remarks>
[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
public sealed class ScriptedEventSource<TEvent>
{
	private readonly Channel<TEvent> _feed = Channel.CreateUnbounded<TEvent>();

	private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _read;

	/// <summary>Gets a value indicating whether the events were asked for.</summary>
	/// <value><see langword="true"/> from the first request for an event on.</value>
	public bool IsRead => Volatile.Read(ref _read) != 0;

	/// <summary>Gets a task that ends when the reader has stopped: the source ended or failed, or the reader was canceled or disposed.</summary>
	/// <value>A task that does not end for a source that nothing reads.</value>
	public Task Stopped => _stopped.Task;

	/// <summary>Adds events, in the order given. An event that is emitted after the source ended is dropped.</summary>
	/// <param name="events">The events.</param>
	/// <exception cref="ArgumentNullException"><paramref name="events"/> is <see langword="null"/>.</exception>
	public void Emit(params TEvent[] events)
	{
		ArgumentNullException.ThrowIfNull(events);

		foreach (TEvent item in events)
		{
			_ = _feed.Writer.TryWrite(item);
		}
	}

	/// <summary>Ends the source: the reader gets what was emitted and then the end.</summary>
	public void Complete() => _ = _feed.Writer.TryComplete();

	/// <summary>Fails the source: the reader gets what was emitted and then the failure.</summary>
	/// <param name="fault">What the reader is thrown.</param>
	/// <exception cref="ArgumentNullException"><paramref name="fault"/> is <see langword="null"/>.</exception>
	public void Fail(Exception fault)
	{
		ArgumentNullException.ThrowIfNull(fault);

		_ = _feed.Writer.TryComplete(fault);
	}

	/// <summary>Reads the events. A source has one reader.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for an event.</param>
	/// <returns>The events, until the source ends.</returns>
	/// <exception cref="InvalidOperationException">The events are read a second time; thrown when the first event is asked for.</exception>
	public async IAsyncEnumerable<TEvent> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		if (Interlocked.Exchange(ref _read, 1) != 0)
		{
			throw new InvalidOperationException("The events of a source are read once.");
		}

		try
		{
			await foreach (TEvent item in _feed.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
			{
				yield return item;
			}
		}
		finally
		{
			_ = _stopped.TrySetResult();
		}
	}
}
