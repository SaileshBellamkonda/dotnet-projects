// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// Looks up SSHFP records. The application implements it: .NET has no resolver that queries this record type or
/// reports DNSSEC validation.
/// </summary>
/// <remarks>
/// <para>
/// An implementation bounds its own time and answer size, and sets the flags of the answer only for what it can
/// vouch for. The verifier stops waiting and drops an oversized answer on its own as well
/// (<see cref="SshSshfpOptions.LookupTimeout"/>, <see cref="SshSshfpOptions.MaximumRecords"/>). It is safe to use
/// from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4255 sections 2.1 and 2.4.
/// </para>
/// </remarks>
public interface ISshSshfpResolver
{
	/// <summary>Looks up the records of a host.</summary>
	/// <param name="hostName">The host name as the caller gave it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the answer. An exception gives no result and trusts nothing.
	/// </returns>
	ValueTask<SshSshfpAnswer> ResolveAsync(string hostName, CancellationToken cancellationToken = default);
}
