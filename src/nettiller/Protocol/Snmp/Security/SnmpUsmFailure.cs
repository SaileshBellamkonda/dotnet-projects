// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Why the security model failed a conversation, for the failures that one exception type cannot tell apart.</summary>
/// <remarks>The values from 1 to 6 are the arcs of the counters of a report below <c>usmStats</c> (RFC 3414 section 5).</remarks>
internal enum SnmpUsmFailure
{
	/// <summary>A report with a counter that is not of the security model.</summary>
	UnknownReport = 0,

	/// <summary>The user does not have the security level of the request.</summary>
	UnsupportedSecurityLevel = 1,

	/// <summary>The time of the request was refused again after synchronizing.</summary>
	NotInTimeWindow = 2,

	/// <summary>The agent does not know the user.</summary>
	UnknownUserName = 3,

	/// <summary>The agent does not know its engine identifier any more.</summary>
	UnknownEngineId = 4,

	/// <summary>The agent refused the authentication code.</summary>
	WrongDigest = 5,

	/// <summary>The agent could not decrypt the request.</summary>
	DecryptionError = 6,

	/// <summary>The answer to discovery named no engine.</summary>
	InvalidDiscovery,

	/// <summary>The boots of the agent's engine are at their maximum.</summary>
	EngineBootsExhausted,
}
