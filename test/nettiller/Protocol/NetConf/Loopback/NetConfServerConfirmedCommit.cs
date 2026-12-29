// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml.Linq;

using static GoldBull.NetTiller.Protocol.NetConf.Loopback.NetConfServerElements;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary><c>commit</c> and the confirmed commit with its timer (RFC 6241 sections 8.3.4.1 and 8.4, erratum 5790).</summary>
/// <param name="server">The server.</param>
internal sealed class NetConfServerConfirmedCommit(NetConfLoopbackServer server)
{
	private const uint DEFAULT_TIMEOUT = 600;

	private Pending? _pending;

	public bool PendingForAnother(uint session) => _pending is { } pending && pending.Owner != session;

	public XElement[] Commit(uint session, XElement operation)
	{
		if (!server.Has("candidate:1.0"))
		{
			return [Error("operation-not-supported")];
		}

		if (server.Locks.HeldByAnother("running", session) || server.Locks.HeldByAnother("candidate", session))
		{
			return [Error("in-use")];
		}

		bool confirmed = operation.Element(Base + "confirmed") is not null;
		string? persist = Text(operation, "persist");
		string? persistId = Text(operation, "persist-id");
		if (confirmed && !server.Has("confirmed-commit:1.1"))
		{
			return [Error("operation-not-supported")];
		}

		if (Refusal(session, persistId) is { } refusal)
		{
			return [refusal];
		}

		uint timeout = DEFAULT_TIMEOUT;
		if (Text(operation, "confirm-timeout") is { } text && (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out timeout) || timeout == 0))
		{
			return [Error("invalid-value")];
		}

		XElement before = _pending?.Before ?? new XElement(server.Datastores["running"]);
		persist ??= _pending?.Persist;
		End();
		server.Datastores["running"] = new(server.Datastores["candidate"]);
		if (confirmed)
		{
			Pending pending = new(before, session, persist);
			_pending = pending;
			pending.Timer = server.Clock.CreateTimer(_ => Expired(pending), state: null, TimeSpan.FromSeconds(timeout), Timeout.InfiniteTimeSpan);
		}

		return [Ok()];
	}

	public XElement[] Cancel(uint session, XElement operation)
	{
		if (!server.Has("confirmed-commit:1.1"))
		{
			return [Error("operation-not-supported")];
		}

		if (_pending is null)
		{
			return [Error("operation-failed")];
		}

		if (Refusal(session, Text(operation, "persist-id")) is { } refusal)
		{
			return [refusal];
		}

		Revert();
		return [Ok()];
	}

	/// <summary>Section 8.4.1: without <c>persist</c> the end of the issuing session reverts.</summary>
	public void SessionEnded(uint session)
	{
		if (_pending is { Persist: null } pending && pending.Owner == session)
		{
			Revert();
		}
	}

	// Who may act on the pending commit: with persist whoever names the token, without it the issuing session.
	private XElement? Refusal(uint session, string? persistId) => _pending switch
	{
		null => persistId is null ? null : Error("invalid-value"),
		{ Persist: { } token } => persistId == token ? null : Error("invalid-value"),
		{ } pending when pending.Owner != session => Error("operation-failed"),
		_ => persistId is null ? null : Error("invalid-value"),
	};

	private void Expired(Pending pending)
	{
		lock (server.Gate)
		{
			if (ReferenceEquals(_pending, pending))
			{
				Revert();
			}
		}
	}

	private void Revert()
	{
		XElement before = _pending!.Before;
		End();
		server.Datastores["running"] = before;
		server.Datastores["candidate"] = new(before);
	}

	private void End()
	{
		_pending?.Timer?.Dispose();
		_pending = null;
	}

	private sealed class Pending(XElement before, uint owner, string? persist)
	{
		public XElement Before { get; } = before;

		public uint Owner { get; } = owner;

		public string? Persist { get; } = persist;

		public ITimer? Timer { get; set; }
	}
}
