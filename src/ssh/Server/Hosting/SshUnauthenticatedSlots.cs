// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Defence;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The room for new connections: how many are taken in a second, and the places of those that have not authenticated,
/// in all and of one source.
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

	// When each connection of the last second was taken; never more of them than the rate allows.
	private readonly Queue<long> _recent = new();
	private int _taken;

	/// <summary>
	/// Takes a place for a new connection; disposing it, more than once too, gives it back. With no end point, the place
	/// counts against no source until <see cref="Slot.TryName"/>.
	/// </summary>
	public bool TryTake(EndPoint? remoteEndPoint, [NotNullWhen(true)] out Slot? slot)
	{
		IPAddress? source = SshSourceAddress.Of(remoteEndPoint, options.IPv6SourcePrefixLength);

		lock (_gate)
		{
			while (_recent.TryPeek(out long first) && time.GetElapsedTime(first) >= RateWindow)
			{
				_ = _recent.Dequeue();
			}

			int ofSource = source is null ? 0 : _sources.GetValueOrDefault(source);

			// What is refused counts for nothing, or a flood would keep the server closed to everyone for good.
			if (_recent.Count >= options.MaximumNewConnectionsPerSecond
				|| _taken >= options.MaximumUnauthenticatedConnections
				|| (source is not null && ofSource >= options.MaximumUnauthenticatedPerSource))
			{
				slot = null;

				return false;
			}

			_recent.Enqueue(time.GetTimestamp());
			_taken++;

			if (source is not null)
			{
				_sources[source] = ofSource + 1;
			}
		}

		slot = new Slot(this, source);

		return true;
	}

	private bool TryName(Slot slot, EndPoint? remoteEndPoint)
	{
		IPAddress? source = SshSourceAddress.Of(remoteEndPoint, options.IPv6SourcePrefixLength);

		if (source is null)
		{
			return true;
		}

		lock (_gate)
		{
			int ofSource = _sources.GetValueOrDefault(source);

			if (ofSource >= options.MaximumUnauthenticatedPerSource)
			{
				return false;
			}

			_sources[source] = ofSource + 1;
			slot.Source = source;
		}

		return true;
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
	internal sealed class Slot(SshUnauthenticatedSlots owner, IPAddress? source) : IDisposable
	{
		private int _released;

		/// <summary>Gets the source the place counts against. The lock of the slots guards it.</summary>
		public IPAddress? Source { get; set; } = source;

		/// <summary>
		/// Counts a place that has no source yet against <paramref name="remoteEndPoint"/>; false when that source holds as
		/// many as it may.
		/// </summary>
		public bool TryName(EndPoint? remoteEndPoint) => owner.TryName(this, remoteEndPoint);

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _released, 1) == 0)
			{
				owner.Release(this);
			}
		}
	}
}
