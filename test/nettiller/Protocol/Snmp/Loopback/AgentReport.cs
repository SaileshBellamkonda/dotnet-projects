// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>The counter a report of the <see cref="SnmpV3Agent"/> carries; the value is its arc below <c>usmStats</c>, 1.3.6.1.6.3.15.1.1 (RFC 3414 section 5).</summary>
internal enum AgentReport
{
	/// <summary><c>usmStatsUnsupportedSecLevels</c>.</summary>
	UnsupportedSecurityLevel = 1,

	/// <summary><c>usmStatsNotInTimeWindows</c>.</summary>
	NotInTimeWindow = 2,

	/// <summary><c>usmStatsUnknownUserNames</c>.</summary>
	UnknownUserName = 3,

	/// <summary><c>usmStatsUnknownEngineIDs</c>.</summary>
	UnknownEngineId = 4,

	/// <summary><c>usmStatsWrongDigests</c>.</summary>
	WrongDigest = 5,

	/// <summary><c>usmStatsDecryptionErrors</c>.</summary>
	DecryptionError = 6,

	/// <summary>A counter no manager knows.</summary>
	UnknownCounter = 99,
}
