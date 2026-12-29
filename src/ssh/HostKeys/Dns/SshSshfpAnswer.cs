// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// The answer to an SSHFP lookup, with what the resolver can vouch for. An answer proves a key only when both flags
/// are set.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4255 section 2.4.
/// </para>
/// </remarks>
public sealed class SshSshfpAnswer
{
	/// <summary>Gets the records of the name.</summary>
	/// <value>In the order of the answer; empty when the name has none.</value>
	public IReadOnlyList<SshSshfpRecord> Records { get; init; } = [];

	/// <summary>Gets whether DNSSEC authenticated the records.</summary>
	/// <value><see langword="false"/>, the default, gives the records no weight.</value>
	public bool IsDnssecValidated { get; init; }

	/// <summary>Gets whether the validation result reached this process where it cannot be altered.</summary>
	/// <value>
	/// <see langword="true"/> when the resolver validates in this process, or reaches the validating resolver over a
	/// secure transport. <see langword="false"/>, the default, makes the answer count as unvalidated.
	/// </value>
	public bool IsTransportSecure { get; init; }
}
