// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Accepts the host certificates of trusted authorities, and leaves everything else to the known hosts.
/// </summary>
/// <remarks>
/// <para>
/// A certificate is accepted when an authority of the options or of the known hosts signed it, it is a host certificate,
/// it is valid now and lists the name the client used, compared without regard to ASCII case and without wildcards. A
/// certificate that cannot be accepted is logged, and its plain key is then judged as a plain host key is: by the trusted
/// and revoked keys of the known hosts.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 section 3.3.
/// </para>
/// </remarks>
public sealed class SshCertificateHostKeyVerifier : ISshHostKeyVerifier
{
	/// <summary>Creates the verifier.</summary>
	/// <param name="options">What is trusted.</param>
	/// <param name="knownHosts">
	/// The keys and authorities known for each host, or <see langword="null"/> to accept certificates only.
	/// </param>
	/// <param name="timeProvider">The clock of the validity, or <see langword="null"/> for the system's.</param>
	/// <param name="logger">The log, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an authority has no scope and does not allow any principal.</exception>
	public SshCertificateHostKeyVerifier(
		SshCertificateTrustOptions options,
		ISshKnownHostStore? knownHosts = null,
		TimeProvider? timeProvider = null,
		ILogger<SshCertificateHostKeyVerifier>? logger = null) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
