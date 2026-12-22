// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Accepts a user whose certificate chain and revocation status pass the checks and whose certificate is mapped to the
/// user name. A server registers it as its public key verifier.
/// </summary>
/// <remarks>
/// <para>
/// A refusal is logged with the time, the certificate's issuer and serial number and the client address. The signature
/// is verified apart by the algorithm.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1, 4 and 5.
/// </para>
/// </remarks>
public sealed class SshX509PublicKeyVerifier : ISshPublicKeyVerifier
{
	/// <summary>Initializes a new instance of the <see cref="SshX509PublicKeyVerifier"/> class.</summary>
	/// <param name="options">The roots, checks and user mapping.</param>
	/// <param name="logger">Where refusals are logged.</param>
	public SshX509PublicKeyVerifier(SshX509UserKeyOptions options, ILogger<SshX509PublicKeyVerifier>? logger = null) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
