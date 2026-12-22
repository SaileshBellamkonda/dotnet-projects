// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// Trusts a server whose certificate chain, revocation status and name pass the checks.
/// </summary>
/// <remarks>
/// <para>
/// A certificate key that fails a check is <see cref="SshHostKeyDecision.Rejected"/>, so that no other source of trust
/// is asked, and the reason is logged with the certificate. A key that is not a certificate key is
/// <see cref="SshHostKeyDecision.Unknown"/>, which leaves it to other verification. The signature over the exchange
/// hash is verified before this by the algorithm.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1, 4 and 5.
/// </para>
/// </remarks>
public sealed class SshX509HostKeyVerifier : ISshHostKeyVerifier
{
	/// <summary>Initializes a new instance of the <see cref="SshX509HostKeyVerifier"/> class.</summary>
	/// <param name="options">The roots and checks.</param>
	/// <param name="logger">Where refusals are logged.</param>
	public SshX509HostKeyVerifier(SshX509HostKeyOptions options, ILogger<SshX509HostKeyVerifier>? logger = null) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
