// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerElements;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>The lock table of the server (RFC 6241 sections 7.5 and 7.6). A holder of 0 is something that is no NETCONF session.</summary>
internal sealed class NetConfServerLocks
{
	private readonly Dictionary<string, uint> _held = new(StringComparer.Ordinal);

	public void HoldForOther(string datastore) => _held[datastore] = 0;

	public uint? Owner(string datastore) => _held.TryGetValue(datastore, out uint owner) ? owner : null;

	public bool HeldByAnother(string datastore, uint session) => _held.TryGetValue(datastore, out uint owner) && owner != session;

	public XElement[] Lock(NetConfLoopbackServer server, uint session, XElement operation)
	{
		if (Choice(operation, "target") is not { } target || !NetConfServerDatastore.Exists(server, target))
		{
			return [Error("invalid-value")];
		}

		if (_held.TryGetValue(target, out uint owner))
		{
			return [LockDenied(owner)];
		}

		if ((target == "candidate" && server.Datastores.CandidateChanged) || (target == "running" && server.ConfirmedCommit.PendingForAnother(session)))
		{
			return [LockDenied(0)];
		}

		_held.Add(target, session);
		return [Ok()];
	}

	public XElement[] Unlock(NetConfLoopbackServer server, uint session, XElement operation)
	{
		if (Choice(operation, "target") is not { } target || Owner(target) != session)
		{
			return [Error("operation-failed")];
		}

		_ = _held.Remove(target);
		server.Datastores.LockReleased(target);
		return [Ok()];
	}

	public IReadOnlyList<string> ReleaseAll(uint session)
	{
		string[] released = [.. _held.Where(entry => entry.Value == session).Select(static entry => entry.Key)];
		foreach (string datastore in released)
		{
			_ = _held.Remove(datastore);
		}

		return released;
	}
}
