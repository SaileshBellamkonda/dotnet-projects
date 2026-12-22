// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Checks a stored or received chain.
/// </summary>
/// <remarks>
/// <para>
/// A chain starts at sequence number 1 with an empty previous digest, and each event after it has the next number and
/// the digest of the one before. The chain is not keyed: whoever can rewrite the store can rebuild it, so a head kept
/// elsewhere is what shows that. See <see cref="SshAuditChain"/> for the digest.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAuditChainVerifier
{
	/// <summary>Checks events, their digests and their links.</summary>
	/// <param name="records">The events in the order they were stored.</param>
	/// <param name="head">A head kept apart from them, or <see langword="null"/> when none is at hand.</param>
	/// <returns>The first fault, or that there is none.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="records"/> is <see langword="null"/>.</exception>
	public static SshAuditVerification Verify(IReadOnlyList<SshAuditRecord> records, SshAuditChainHead? head = null) =>
		throw new NotImplementedException();

	/// <summary>Checks the links alone, for events whose content is not at hand or was shortened on the way.</summary>
	/// <param name="points">The places in the order they were received.</param>
	/// <param name="head">A head kept apart from them, or <see langword="null"/> when none is at hand.</param>
	/// <returns>The first fault, or that there is none. It cannot be <see cref="SshAuditChainFault.Altered"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="points"/> is <see langword="null"/>.</exception>
	public static SshAuditVerification VerifyLinks(IReadOnlyList<SshAuditChainPoint> points, SshAuditChainHead? head = null) =>
		throw new NotImplementedException();
}
