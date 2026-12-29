// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The places of password checks that run at once, with a share for each client address.</summary>
/// <remarks>
/// <para>
/// Who waits is served in the order of arrival, except that one whose address holds its whole share is passed over until
/// it holds less. A client of IPv6 counts by the first 64 bits of its address, which one host or site has to itself. A
/// client without an address is held to the total alone.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshPamHelperSlots(int total, int perSource)
{
	private readonly int _total = Math.Max(1, total);
	private readonly int _perSource = Math.Max(1, perSource);
	private readonly Lock _gate = new();
	private readonly Dictionary<IPAddress, int> _held = [];
	private readonly LinkedList<Waiter> _waiting = new();
	private int _taken;

	/// <summary>Takes a place, waiting for one.</summary>
	/// <param name="client">The address of the client, or <see langword="null"/> when there is none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what gives the place back, to be called once.</returns>
	public async Task<Action> EnterAsync(EndPoint? client, CancellationToken cancellationToken = default)
	{
		Waiter waiter = new(SourceOf(client));
		LinkedListNode<Waiter> node;

		lock (_gate)
		{
			node = _waiting.AddLast(waiter);
			Serve();
		}

		using (cancellationToken.Register(() => Leave(node, cancellationToken)))
		{
			await waiter.Served.Task.ConfigureAwait(false);
		}

		return () => Release(waiter.Source);
	}

	private static IPAddress? SourceOf(EndPoint? client)
	{
		if (client is not IPEndPoint { Address: IPAddress address })
		{
			return null;
		}

		if (address.IsIPv4MappedToIPv6)
		{
			return address.MapToIPv4();
		}

		if (address.AddressFamily != AddressFamily.InterNetworkV6)
		{
			return address;
		}

		byte[] bytes = address.GetAddressBytes();
		Array.Clear(bytes, 8, 8);

		return new IPAddress(bytes);
	}

	// Under the gate.
	private void Serve()
	{
		for (LinkedListNode<Waiter>? node = _waiting.First; node is not null && _taken < _total;)
		{
			LinkedListNode<Waiter>? next = node.Next;
			IPAddress? source = node.Value.Source;

			if (source is null || _held.GetValueOrDefault(source) < _perSource)
			{
				_taken++;

				if (source is not null)
				{
					_held[source] = _held.GetValueOrDefault(source) + 1;
				}

				_waiting.Remove(node);
				node.Value.Served.SetResult();
			}

			node = next;
		}
	}

	private void Leave(LinkedListNode<Waiter> node, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			// One that was served meanwhile has its place and gives it back as any other.
			if (node.List is not null)
			{
				_waiting.Remove(node);
				node.Value.Served.SetCanceled(cancellationToken);
			}
		}
	}

	private void Release(IPAddress? source)
	{
		lock (_gate)
		{
			_taken--;

			if (source is not null && --_held[source] == 0)
			{
				_ = _held.Remove(source);
			}

			Serve();
		}
	}

	private sealed class Waiter(IPAddress? source)
	{
		public IPAddress? Source { get; } = source;

		public TaskCompletionSource Served { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
