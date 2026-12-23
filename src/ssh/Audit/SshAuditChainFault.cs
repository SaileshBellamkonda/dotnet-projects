// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// How a chain is broken.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAuditChainFault
{
	/// <summary>Nothing is wrong that the chain can show.</summary>
	None = 0,

	/// <summary>The digest of an event is not the one of its content.</summary>
	Altered = 1,

	/// <summary>
	/// An event does not follow the one before it: something was removed, moved or put in. Also when the events do not
	/// lead to a head kept apart.
	/// </summary>
	NotLinked = 2,

	/// <summary>The newest events, known from a head kept apart, are gone.</summary>
	TailMissing = 3,
}
