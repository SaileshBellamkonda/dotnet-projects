// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Checks the stored entries against the signed checkpoints. It only reads.</summary>
public interface ILogCheckpointVerifier
{
	/// <summary>Verifies the chain and every sealed window.</summary>
	/// <param name="trustedPublicKeys">The public keys to trust, in PEM form. They never come from the database.</param>
	/// <param name="published">The published checkpoints, or <see langword="null"/> when there are none to compare.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="trustedPublicKeys"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when there is no key, or one is not an ECDSA P-384 public key.</exception>
	Task<LogVerificationReport> VerifyAsync(
		IReadOnlyCollection<string> trustedPublicKeys,
		IReadOnlyList<LogCheckpoint>? published = null,
		CancellationToken cancellationToken = default);
}
