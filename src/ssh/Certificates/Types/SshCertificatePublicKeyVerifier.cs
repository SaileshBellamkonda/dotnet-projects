// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authentication;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Accepts the user certificates of trusted authorities.
/// </summary>
/// <remarks>
/// <para>
/// The signature of the authority is checked before anything else. The certificate must be a user certificate, be valid
/// now, list the user name and have no unknown critical option. What it does not permit is not enabled, and what the
/// policy of the server denies stays denied. A plain public key is not accepted.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.3, 2.4, 3.1 and 3.4.
/// </para>
/// </remarks>
public sealed class SshCertificatePublicKeyVerifier : ISshPublicKeyVerifier
{
	/// <summary>Creates the verifier.</summary>
	/// <param name="options">What is trusted.</param>
	/// <param name="timeProvider">The clock of the validity, or <see langword="null"/> for the system's.</param>
	/// <param name="logger">The log, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an authority has no scope and does not allow any principal.</exception>
	public SshCertificatePublicKeyVerifier(
		SshCertificateTrustOptions options,
		TimeProvider? timeProvider = null,
		ILogger<SshCertificatePublicKeyVerifier>? logger = null) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
