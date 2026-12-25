// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Defence;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The room for new connections: how many are taken in a second, in all and of one source, and the places of those that
/// have not authenticated, in all and of one source.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshUnauthenticatedSlots(SshServerDefenceOptions options, TimeProvider time)
{
	private static readonly TimeSpan RateWindow = TimeSpan.FromSeconds(1);

	private readonly Lock _gate = new();
	private readonly Dictionary<IPAddress, int> _sources = [];

	// When each connection of the last second was taken; never more of them than the rate allows. A list, so that one that
	// is refused once its source is known can give its share of the rate back.
	private readonly LinkedList<long> _recent = [];

	// When each connection of the last second was counted for its source, and how many each source has. A connection is
	// counted once, and only where it got a place, so there are no more of these than of places given within a second.
	private readonly Queue<(long At, IPAddress Source)> _named = new();
	private readonly Dictionary<IPAddress, int> _lately = [];
	private int _taken;
	private volatile SshServerDefenceOptions _options = options;

	/// <summary>Takes other limits over, keeping what is counted.</summary>
	public void Update(SshServerDefenceOptions next) => _options = next;

	/// <summary>
	/// Takes a place for a new connection; disposing it, more than once too, gives it back. With no end point, the place
	/// counts against no source until <see cref="Slot.TryName"/>.
	/// </summary>
	public bool TryTake(EndPoint? remoteEndPoint, [NotNullWhen(true)] out Slot? slot)
	{
		IPAddress? source = SshSourceAddress.Of(remoteEndPoint, _options.IPv6SourcePrefixLength);

		LinkedListNode<long> rate;

		lock (_gate)
		{
			Expire();

			int ofSource = source is null ? 0 : _sources.GetValueOrDefault(source);

			// What is refused counts for nothing, or a flood would keep the server closed to everyone for good.
			if (_recent.Count >= _options.MaximumNewConnectionsPerSecond
				|| _taken >= _options.MaximumUnauthenticatedConnections
				|| (source is not null && (ofSource >= _options.MaximumUnauthenticatedPerSource || IsOverItsRate(source))))
			{
				slot = null;

				return false;
			}

			rate = _recent.AddLast(time.GetTimestamp());
			_taken++;

			if (source is not null)
			{
				_sources[source] = ofSource + 1;
				Count(source);
			}
		}

		slot = new Slot(this, source, rate);

		return true;
	}

	private bool TryName(Slot slot, EndPoint? remoteEndPoint, out bool overRate)
	{
		IPAddress? source = SshSourceAddress.Of(remoteEndPoint, _options.IPv6SourcePrefixLength);
		overRate = false;

		if (source is null)
		{
			return true;
		}

		lock (_gate)
		{
			Expire();

			if (IsOverItsRate(source))
			{
				// It takes nothing from the others: one that has left the second already has nothing to give back.
				if (slot.Rate.List is not null)
				{
					_recent.Remove(slot.Rate);
				}

				overRate = true;

				return false;
			}

			// Counted when it is named, however late that is, or holding the name back would pass the rate of the source.
			Count(source);
			int ofSource = _sources.GetValueOrDefault(source);

			if (ofSource >= _options.MaximumUnauthenticatedPerSource)
			{
				return false;
			}

			_sources[source] = ofSource + 1;
			slot.Source = source;
		}

		return true;
	}

	private void Expire()
	{
		while (_recent.First is { } first && time.GetElapsedTime(first.Value) >= RateWindow)
		{
			_recent.RemoveFirst();
		}

		while (_named.TryPeek(out (long At, IPAddress Source) oldest) && time.GetElapsedTime(oldest.At) >= RateWindow)
		{
			_ = _named.Dequeue();

			if (_lately[oldest.Source] == 1)
			{
				_ = _lately.Remove(oldest.Source);
			}
			else
			{
				_lately[oldest.Source]--;
			}
		}
	}

	private bool IsOverItsRate(IPAddress source) =>
		_lately.GetValueOrDefault(source) >= _options.MaximumNewConnectionsPerSecondPerSource;

	private void Count(IPAddress source)
	{
		_named.Enqueue((time.GetTimestamp(), source));
		_lately[source] = _lately.GetValueOrDefault(source) + 1;
	}

	private void Release(Slot slot)
	{
		lock (_gate)
		{
			_taken--;

			if (slot.Source is not { } source)
			{
				return;
			}

			if (_sources[source] == 1)
			{
				_ = _sources.Remove(source);
			}
			else
			{
				_sources[source]--;
			}
		}
	}

	/// <summary>The place of one connection.</summary>
	internal sealed class Slot(SshUnauthenticatedSlots owner, IPAddress? source, LinkedListNode<long> rate) : IDisposable
	{
		private int _released;

		/// <summary>Gets the source the place counts against. The lock of the slots guards it.</summary>
		public IPAddress? Source { get; set; } = source;

		/// <summary>Gets the share of the rate of all sources that the place took.</summary>
		public LinkedListNode<long> Rate => rate;

		/// <summary>
		/// Counts a place that has no source yet against <paramref name="remoteEndPoint"/>; false when that source holds as
		/// many as it may, or has brought as many in a second, which <paramref name="overRate"/> then says.
		/// </summary>
		public bool TryName(EndPoint? remoteEndPoint, out bool overRate) => owner.TryName(this, remoteEndPoint, out overRate);

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0)
			{
				owner.Release(this);
			}
		}
	}
}
