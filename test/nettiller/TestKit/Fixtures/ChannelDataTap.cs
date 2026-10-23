// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Diagnostics.CodeAnalysis;

using FxSsh.Messages;
using FxSsh.Messages.Connection;
using FxSsh.Services;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Hands the channel data of one FxSsh connection to its subscribers on the thread that reads the socket, at the moment the data arrives, instead of later on the message loop of FxSsh.
/// </summary>
/// <remarks>
/// <para>
/// FxSsh queues every message of a connection service (channel requests, channel data, end-of-file and close) and a second task, its message loop, takes them from the queue and raises
/// the events of the channel (<c>DataReceived</c> among them). When the session ends, because the client sent a disconnect or the socket closed, FxSsh cancels that loop and the messages
/// that are still queued are never delivered. A client that sends its last line and disconnects at once loses that line whenever the loop is scheduled late. NetTiller closes a connection
/// client first, without the channel close handshake that an SSH client library performs when it disposes the shell stream first, so this is the normal end of every NetTiller session: the
/// server then has to keep the data it has already read from the socket, as every SSH server does.
/// </para>
/// <para>
/// The tap replaces the queue of the connection service with one that offers each message to the subscribers before it stores it. The message loop keeps taking from the replacement queue
/// as before, so the events of FxSsh (window accounting, end-of-file, close) are raised exactly as they were. A channel is served either through the tap or through the
/// <c>DataReceived</c> event of FxSsh, never both: a subscriber must not also listen to the event.
/// </para>
/// <para>
/// This relies on the private queue field of the pinned FxSsh package. <see cref="Install"/> throws when the field is not as expected, so that a package update cannot silently bring the
/// lost lines back.
/// </para>
/// </remarks>
internal sealed class ChannelDataTap
{
	private static readonly FieldInfo? _queueField = typeof(ConnectionService).GetField("_messageQueue", BindingFlags.Instance | BindingFlags.NonPublic);

	private readonly ConcurrentDictionary<uint, Action<ReadOnlyMemory<byte>>> _subscribers = new();

	private readonly Action<string> _report;

	private ChannelDataTap(Action<string> report)
	{
		_report = report;
	}

	/// <summary>Puts a tap in front of the message queue of a connection service.</summary>
	/// <param name="service">The connection service of a session that was just registered (before the client sent a message to it).</param>
	/// <param name="report">Receives the text of a subscriber that threw; the exception does not reach FxSsh.</param>
	/// <returns>The tap of the service.</returns>
	/// <exception cref="InvalidOperationException">The queue of the connection service is not where the pinned FxSsh package keeps it.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The replacement queue is owned by the connection service from here on, like the queue it replaces; FxSsh never disposes either.")]
	public static ChannelDataTap Install(ConnectionService service, Action<string> report)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(report);

		if (_queueField is not { } field
			|| field.FieldType != typeof(BlockingCollection<ConnectionServiceMessage>)
			|| field.GetValue(service) is not BlockingCollection<ConnectionServiceMessage> original)
		{
			throw new InvalidOperationException("FxSsh no longer keeps the messages of a connection service in a private BlockingCollection field named _messageQueue: update ChannelDataTap for the new package version.");
		}

		ChannelDataTap tap = new(report);
		field.SetValue(service, new BlockingCollection<ConnectionServiceMessage>(new TapQueue(tap)));

		// The message loop of FxSsh is blocked in Take on the original queue (or has not started yet and will read the new field). One message that FxSsh ignores makes it come back to the
		// field, which now holds the replacement; the original queue is never used again.
		original.Add(new ShouldIgnoreMessage());
		return tap;
	}

	/// <summary>Registers a subscriber for the data of a channel; subscribers of one channel are called in the order they registered.</summary>
	/// <param name="serverChannelId">The channel number the server gave the channel (<see cref="Channel.ServerChannelId"/>).</param>
	/// <param name="subscriber">Called with the payload of every channel-data message, in order, on the thread that read it from the socket; it must copy what it keeps and must not block.</param>
	public void Subscribe(uint serverChannelId, Action<ReadOnlyMemory<byte>> subscriber)
	{
		ArgumentNullException.ThrowIfNull(subscriber);

		_ = _subscribers.AddOrUpdate(serverChannelId, subscriber, (_, existing) => existing + subscriber);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A subscriber that fails must not take FxSsh's receive loop down; the failure is reported to the server, whose tests can assert that no error was recorded.")]
	private void Offer(ConnectionServiceMessage message)
	{
		if (message is not ChannelDataMessage data || !_subscribers.TryGetValue(data.RecipientChannel, out Action<ReadOnlyMemory<byte>>? subscriber))
		{
			return;
		}

		try
		{
			subscriber(data.Data);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_report("Channel data subscriber failed: " + ex.GetType().Name + ": " + ex.Message);
		}
	}

	/// <summary>The collection behind the replacement queue: a first-in first-out queue that offers each message to the tap before it stores it.</summary>
	private sealed class TapQueue(ChannelDataTap tap) : IProducerConsumerCollection<ConnectionServiceMessage>
	{
		private readonly ConcurrentQueue<ConnectionServiceMessage> _queue = new();

		public int Count => _queue.Count;

		public bool IsSynchronized => false;

		public object SyncRoot => throw new NotSupportedException();

		public bool TryAdd(ConnectionServiceMessage item)
		{
			tap.Offer(item);
			_queue.Enqueue(item);
			return true;
		}

		public bool TryTake([MaybeNullWhen(false)] out ConnectionServiceMessage item) => _queue.TryDequeue(out item);

		public ConnectionServiceMessage[] ToArray() => [.. _queue];

		public void CopyTo(ConnectionServiceMessage[] array, int index) => _queue.CopyTo(array, index);

		public void CopyTo(Array array, int index) => ((ICollection)_queue).CopyTo(array, index);

		public IEnumerator<ConnectionServiceMessage> GetEnumerator() => _queue.GetEnumerator();

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
