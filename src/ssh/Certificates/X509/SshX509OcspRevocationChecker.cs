// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// The revocation checker used unless another is set. It takes a verified stapled response and asks the responder of
/// the certificate otherwise.
/// </summary>
/// <remarks>
/// <para>
/// A certificate that names no responder is good. One that names a responder is
/// <see cref="SshX509RevocationStatus.Unavailable"/> when neither a stapled nor a fetched response passes the checks,
/// so the key is refused.
/// </para>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 5; RFC 6960 sections 3.2 and 4.2.2.2.
/// </para>
/// </remarks>
public sealed class SshX509OcspRevocationChecker : ISshX509RevocationChecker
{
	/// <summary>Initializes a new instance of the <see cref="SshX509OcspRevocationChecker"/> class.</summary>
	/// <param name="client">What sends requests.</param>
	/// <param name="timeout">How long one request may take; 10 seconds when <see langword="null"/>.</param>
	/// <param name="timeProvider">The clock of the response times, or <see langword="null"/> for the system clock.</param>
	public SshX509OcspRevocationChecker(ISshX509OcspClient client, TimeSpan? timeout = null, TimeProvider? timeProvider = null) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<SshX509RevocationStatus> CheckAsync(
		X509Certificate2 certificate,
		X509Certificate2 issuer,
		IReadOnlyList<ReadOnlyMemory<byte>> stapledResponses,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
