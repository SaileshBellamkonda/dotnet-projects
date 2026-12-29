// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>A way in which the server misbehaves on purpose. The faults of the hello stay; every other one applies to the next reply.</summary>
internal enum NetConfServerFault
{
	HelloWithoutBase11,
	HelloWithoutSessionId,
	WrongFraming,
	CloseMidReply,
	OversizedReply,
	WrongMessageId,
	MissingMessageId,
	DuplicateReply,
	UnsolicitedReply,
	AnotherSessionReply,
	EveryErrorTag,
	WarningOnly,
	NoReply,
	ByteByByte,
}

/// <summary>The faults that a test injected and the replies it scripted.</summary>
internal sealed class NetConfServerFaults
{
	// The tags of appendix A, in its order.
	private static readonly string[] _everyTag =
		["in-use", "invalid-value", "too-big", "missing-attribute", "bad-attribute", "unknown-attribute", "missing-element", "bad-element", "unknown-element", "unknown-namespace", "access-denied", "lock-denied",
			"resource-denied", "rollback-failed", "data-exists", "data-missing", "operation-not-supported", "operation-failed", "partial-operation", "malformed-message"];

	private readonly Lock _gate = new();

	private readonly HashSet<NetConfServerFault> _injected = [];

	public System.Collections.Concurrent.ConcurrentDictionary<string, XElement> Replies { get; } = new(StringComparer.Ordinal);

	public void Add(NetConfServerFault fault)
	{
		lock (_gate)
		{
			_ = _injected.Add(fault);
		}
	}

	public bool Has(NetConfServerFault fault)
	{
		lock (_gate)
		{
			return _injected.Contains(fault);
		}
	}

	/// <summary>Uses up a fault of a reply.</summary>
	public bool Take(NetConfServerFault fault, bool onlyReply = true)
	{
		lock (_gate)
		{
			return onlyReply && _injected.Remove(fault);
		}
	}

	public void ChangeContent(XElement reply, int oversizedBytes)
	{
		if (Take(NetConfServerFault.OversizedReply))
		{
			reply.ReplaceNodes(new XElement(NetConfServerElements.Base + "data", new XElement(XName.Get("padding", "urn:example:padding"), new string('x', oversizedBytes))));
		}

		if (Take(NetConfServerFault.EveryErrorTag))
		{
			reply.ReplaceNodes(_everyTag.Select(static tag => tag == "lock-denied" ? NetConfServerElements.LockDenied(0) : NetConfServerElements.Error(tag)));
		}

		if (Take(NetConfServerFault.WarningOnly))
		{
			reply.ReplaceNodes(NetConfServerElements.Error("operation-failed", "application", "warning"));
		}
	}
}
