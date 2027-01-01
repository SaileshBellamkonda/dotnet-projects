// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The events of one long-lived operation, in a bounded buffer that one consumer reads.
/// </summary>
/// <typeparam name="TEvent">The type of an event.</typeparam>
/// <remarks>This version declares the type and does not implement it: no member of the runner returns a stream yet.</remarks>
[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "A stream of events, as an asynchronous stream of the language is; it is no System.IO.Stream.")]
public sealed class DeviceEventStream<TEvent> : IAsyncDisposable
{
	private const string NOT_IMPLEMENTED = "Operation streams are not implemented yet.";

	private DeviceEventStream()
	{
	}

	/// <summary>Gets a task that ends when the stream has ended.</summary>
	/// <value>A task that completes when the device or the consumer ended the stream, and that fails with the classified failure otherwise.</value>
	public Task Completion => throw new NotSupportedException(NOT_IMPLEMENTED);

	/// <summary>Gets the number of events the stream has given to its consumer.</summary>
	/// <value>Zero for a stream that nothing was read from.</value>
	public long EventCount => throw new NotSupportedException(NOT_IMPLEMENTED);

	/// <summary>Gets the number of events that were dropped because the buffer was full.</summary>
	/// <value>Zero unless the policy of the stream is <see cref="DeviceStreamOverflowPolicy.DropOldest"/>.</value>
	public long DroppedCount => throw new NotSupportedException(NOT_IMPLEMENTED);

	/// <summary>Reads the events in the order they arrived, until the stream ends.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for an event.</param>
	/// <returns>The events. A stream that failed throws its failure after the events that arrived before it.</returns>
	public IAsyncEnumerable<TEvent> ReadAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException(NOT_IMPLEMENTED);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
