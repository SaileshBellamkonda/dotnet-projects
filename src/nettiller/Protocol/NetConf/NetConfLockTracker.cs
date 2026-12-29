// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The locks that a session holds (RFC 6241 section 7.5).</summary>
internal sealed class NetConfLockTracker
{
	private readonly Lock _gate = new();

	private readonly List<NetConfDatastore> _held = [];

	internal bool Any => Held.Count > 0;

	internal IReadOnlyList<NetConfDatastore> Held
	{
		get
		{
			lock (_gate)
			{
				return [.. _held];
			}
		}
	}

	internal void Add(NetConfDatastore datastore)
	{
		lock (_gate)
		{
			if (!_held.Contains(datastore))
			{
				_held.Add(datastore);
			}
		}
	}

	internal void Remove(NetConfDatastore datastore)
	{
		lock (_gate)
		{
			_ = _held.Remove(datastore);
		}
	}
}
