// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>One message that waits to be written to a client.</summary>
/// <param name="Frame">The message, or <see langword="null"/> when it is made as it is written.</param>
/// <param name="Late">What makes the message as it is written, so that one of its kind waits at a time.</param>
/// <param name="Data">The bytes of channel data in it.</param>
/// <param name="Written">What is told once it was written.</param>
internal readonly record struct SshBrokerOutgoing(byte[]? Frame, Func<byte[]>? Late, int Data, Action? Written)
{
	// A late message is short, and at most one of a kind waits for a channel.
	private const int LATE_LENGTH = 64;

	public int Length => Frame?.Length ?? LATE_LENGTH;
}

/// <summary>
/// What waits to be written to one client, in its order and within its bounds. Nothing that adds to it waits for the
/// client except <see cref="TryAddData"/>'s caller, which is what reads the data from the server.
/// </summary>
/// <remarks>Specification: none (GoldBull design); <c>docs/dev/ssh/broker.md</c>.</remarks>
internal sealed class SshBrokerOutbox : IDisposable
{
	private readonly Lock _gate = new();
	private readonly Queue<SshBrokerOutgoing> _items = new();
	private readonly SemaphoreSlim _ready = new(0);
	private readonly SshBrokerSignal _room = new();
	private int _bytes;
	private int _data;

	/// <summary>Adds a message that is no channel data.</summary>
	/// <returns><see langword="false"/> when too much waits, and the client is to be closed.</returns>
	public bool TryAdd(byte[] frame, Action? written = null) => TryAdd(new SshBrokerOutgoing(frame, Late: null, Data: 0, written));

	/// <summary>Adds a message that is made when it is written.</summary>
	public bool TryAdd(Func<byte[]> late) => TryAdd(new SshBrokerOutgoing(Frame: null, late, Data: 0, Written: null));

	/// <summary>Adds channel data when there is room for it.</summary>
	/// <param name="frame">The message.</param>
	/// <param name="data">The bytes of channel data in it.</param>
	/// <param name="written">What is told once it was written.</param>
	/// <param name="room">Completes when something was written, when there was no room.</param>
	public bool TryAddData(byte[] frame, int data, Action written, out Task room)
	{
		lock (_gate)
		{
			room = _room.Next;

			if (_data + data > SshBrokerProtocol.MAXIMUM_QUEUED_DATA || _bytes + frame.Length > SshBrokerProtocol.MAXIMUM_QUEUED)
			{
				return false;
			}

			Add(new SshBrokerOutgoing(frame, Late: null, data, written));

			return true;
		}
	}

	public async ValueTask<SshBrokerOutgoing> TakeAsync(CancellationToken cancellationToken)
	{
		await _ready.WaitAsync(cancellationToken).ConfigureAwait(false);

		lock (_gate)
		{
			return _items.Dequeue();
		}
	}

	/// <summary>Frees the room of a message that was written.</summary>
	public void Done(in SshBrokerOutgoing item)
	{
		lock (_gate)
		{
			_bytes -= item.Length;
			_data -= item.Data;
		}

		item.Written?.Invoke();
		_room.Set();
	}

	public void Dispose() => _ready.Dispose();

	private bool TryAdd(SshBrokerOutgoing item)
	{
		lock (_gate)
		{
			if (_bytes + item.Length > SshBrokerProtocol.MAXIMUM_QUEUED)
			{
				return false;
			}

			Add(item);

			return true;
		}
	}

	private void Add(SshBrokerOutgoing item)
	{
		_items.Enqueue(item);
		_bytes += item.Length;
		_data += item.Data;
		_ready.Release();
	}
}
