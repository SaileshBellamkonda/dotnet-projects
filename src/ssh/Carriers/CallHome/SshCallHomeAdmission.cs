// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// Counts who is pending and how often each source connects. A connection without an IP address counts towards the
/// total only.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshCallHomeAdmission(int maximumPending, int maximumPerAddress, int maximumPerSecond, TimeProvider time)
{
	private static TimeSpan Window => TimeSpan.FromSeconds(1);

	private readonly Lock _gate = new();

	// Only sources that were let in are kept, and only while they are pending or their second is running.
	private readonly Dictionary<IPAddress, Source> _sources = [];
	private long _purged = time.GetTimestamp();
	private int _pending;

	/// <summary>Takes a place for a connection; <see langword="false"/> when a limit is reached.</summary>
	public bool TryTake(IPAddress? address)
	{
		lock (_gate)
		{
			Purge();

			if (_pending >= maximumPending)
			{
				return false;
			}

			if (address is not null)
			{
				if (!_sources.TryGetValue(address, out Source? source))
				{
					_sources.Add(address, source = new Source());
				}

				Expire(source);

				if (source.Pending >= maximumPerAddress || source.Recent.Count >= maximumPerSecond)
				{
					return false;
				}

				source.Pending++;
				source.Recent.Enqueue(time.GetTimestamp());
			}

			_pending++;

			return true;
		}
	}

	/// <summary>Gives the place back once the connection is no longer pending.</summary>
	public void Release(IPAddress? address)
	{
		lock (_gate)
		{
			_pending--;

			if (address is not null && _sources.TryGetValue(address, out Source? source))
			{
				source.Pending--;
			}
		}
	}

	private void Expire(Source source)
	{
		while (source.Recent.TryPeek(out long taken) && time.GetElapsedTime(taken) >= Window)
		{
			_ = source.Recent.Dequeue();
		}
	}

	private void Purge()
	{
		if (time.GetElapsedTime(_purged) < Window)
		{
			return;
		}

		_purged = time.GetTimestamp();

		foreach ((IPAddress address, Source source) in _sources)
		{
			Expire(source);

			if (source.Pending == 0 && source.Recent.Count == 0)
			{
				// Removing does not disturb the enumeration of a dictionary.
				_ = _sources.Remove(address);
			}
		}
	}

	private sealed class Source
	{
		public int Pending { get; set; }

		public Queue<long> Recent { get; } = new();
	}
}
