// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// Which source is asked first, the local verifier or DNS.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4255 section 2.2.
/// </para>
/// </remarks>
public enum SshSshfpOrder
{
	/// <summary>The local verifier first; DNS only for a key it does not know.</summary>
	LocalFirst = 0,

	/// <summary>
	/// DNS first, for fully qualified names. A name without a dot is still checked locally first.
	/// </summary>
	DnsFirst = 1,
}
